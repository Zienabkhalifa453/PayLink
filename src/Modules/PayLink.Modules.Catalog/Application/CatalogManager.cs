using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Audit;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Catalog;
using PayLink.Modules.Catalog.Domain;
using PayLink.Modules.Catalog.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Catalog.Application;

/// <summary>Browsing the catalog (FR-7) and the admin's changes to it (FR-6). Every change is audited (FR-25).</summary>
public sealed partial class CatalogManager(
    CatalogDbContext db,
    IBillerGateway billers,
    IAuditTrail audit,
    IOptionsSnapshot<CatalogOptions> globalRange,
    TimeProvider clock)
{
    private static readonly TimeSpan _patternTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>US-2.03: the billers and services customers can pay now. Staff may ask for disabled ones too.</summary>
    public async Task<IReadOnlyList<BillerView>> ListAsync(bool includeDisabled, CancellationToken ct)
    {
        var billerList = await Billers().Where(b => includeDisabled || b.Enabled).OrderBy(b => b.Name).ToListAsync(ct);
        return billerList
            .Select(b => new BillerView(
                b.Id,
                b.Code,
                b.Name,
                b.Category,
                b.Enabled,
                b.Services.Where(s => includeDisabled || s.Enabled).OrderBy(s => s.Name).Select(s => View(b, s)).ToList()))
            .Where(b => includeDisabled || b.Services.Count > 0)
            .ToList();
    }

    /// <summary>US-2.03 AC3: a service and its fields. Customers do not see disabled ones (AC2).</summary>
    public async Task<Result<ServiceView>> GetServiceAsync(Guid serviceId, bool includeDisabled, CancellationToken ct)
    {
        var biller = await Billers().FirstOrDefaultAsync(b => b.Services.Any(s => s.Id == serviceId), ct);
        var service = biller?.Services.Single(s => s.Id == serviceId);
        if (biller is null || service is null || (!includeDisabled && !(biller.Enabled && service.Enabled)))
        {
            return CatalogErrors.ServiceNotFound;
        }

        return View(biller, service);
    }

    /// <summary>US-2.01: an admin adds a biller with its services.</summary>
    public async Task<Result<BillerView>> AddBillerAsync(Guid adminId, AddBillerRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var code = request.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!BillerCodeFormat().IsMatch(code))
        {
            return Error.Validation("code must be 2 to 30 lower-case letters, digits or dashes, starting with a letter.");
        }

        if (Required(request.Name, "name", 100) is { } nameError)
        {
            return nameError;
        }

        if (request.Category is not { } category || !Enum.IsDefined(category))
        {
            return Error.Validation("category is required: Electricity, Water, Mobile or Internet.");
        }

        if (request.Services is not { Count: > 0 })
        {
            return Error.Validation("A biller needs at least one service.");
        }

        foreach (var definition in request.Services)
        {
            if (CheckService(definition) is { } serviceError)
            {
                return serviceError;
            }
        }

        var enabled = request.Enabled ?? true;
        if (enabled && !billers.HasIntegration(code))
        {
            return CatalogErrors.IntegrationMissing(code);
        }

        var name = request.Name!.Trim();
        if (await db.Billers.AnyAsync(b => b.Code == code || b.Name == name, ct))
        {
            return CatalogErrors.BillerAlreadyExists;
        }

        var now = clock.GetUtcNow();
        var biller = Biller.Create(code, name, category, enabled, now);
        foreach (var definition in request.Services)
        {
            AddService(biller, definition, now);
        }

        db.Billers.Add(biller);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            return CatalogErrors.BillerAlreadyExists; // Another admin added it at the same moment.
        }

        await audit.RecordAsync(
            new AuditEntry(adminId, "BILLER_ADDED", biller.Id, Reason(request.Reason, "Biller added"), Describe(biller)), ct);
        return ToView(biller);
    }

    /// <summary>US-2.01: an admin adds a service to an existing biller.</summary>
    public async Task<Result<ServiceView>> AddServiceAsync(Guid adminId, string code, ServiceDefinition request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (CheckService(request) is { } invalid)
        {
            return invalid;
        }

        var biller = await FindBillerAsync(code, ct);
        if (biller is null)
        {
            return CatalogErrors.BillerNotFound;
        }

        var service = AddService(biller, request, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(
            new AuditEntry(adminId, "SERVICE_ADDED", service.Id, Reason(request.Reason, "Service added"), Describe(biller, service)), ct);
        return View(biller, service);
    }

    /// <summary>US-2.02: rename, enable or disable a biller. Disabling stops new Quotes and payments only (D-19).</summary>
    public async Task<Result<BillerView>> UpdateBillerAsync(Guid adminId, string code, UpdateBillerRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var biller = await FindBillerAsync(code, ct);
        if (biller is null)
        {
            return CatalogErrors.BillerNotFound;
        }

        var now = clock.GetUtcNow();
        if (request.Name is not null)
        {
            if (Required(request.Name, "name", 100) is { } nameError)
            {
                return nameError;
            }

            var name = request.Name.Trim();
            if (await db.Billers.AnyAsync(b => b.Name == name && b.Id != biller.Id, ct))
            {
                return CatalogErrors.BillerAlreadyExists;
            }

            biller.Rename(name, now);
        }

        if (request.Enabled is { } enabled)
        {
            if (enabled && !billers.HasIntegration(biller.Code))
            {
                return CatalogErrors.IntegrationMissing(biller.Code); // US-5.04 AC2.
            }

            biller.SetEnabled(enabled, now);
        }

        await db.SaveChangesAsync(ct);
        var action = request.Enabled switch
        {
            true => "BILLER_ENABLED",
            false => "BILLER_DISABLED",
            null => "BILLER_UPDATED",
        };
        await audit.RecordAsync(new AuditEntry(adminId, action, biller.Id, Reason(request.Reason, "Biller changed"), Describe(biller)), ct);
        return ToView(biller);
    }

    /// <summary>US-2.02: change a service. A new range applies to new Quotes only (AC3).</summary>
    public async Task<Result<ServiceView>> UpdateServiceAsync(Guid adminId, Guid serviceId, UpdateServiceRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var biller = await Billers(tracked: true).FirstOrDefaultAsync(b => b.Services.Any(s => s.Id == serviceId), ct);
        var service = biller?.Services.Single(s => s.Id == serviceId);
        if (biller is null || service is null)
        {
            return CatalogErrors.ServiceNotFound;
        }

        var now = clock.GetUtcNow();
        if (request.Name is not null)
        {
            if (Required(request.Name, "name", 100) is { } nameError)
            {
                return nameError;
            }

            service.Rename(request.Name.Trim(), now);
        }

        if (request.MinAmount is not null || request.MaxAmount is not null)
        {
            var min = request.MinAmount ?? service.MinAmount;
            var max = request.MaxAmount ?? service.MaxAmount;
            if (CheckRange(min, max) is { } rangeError)
            {
                return rangeError;
            }

            service.SetRange(min, max, now);
        }

        if (request.Enabled is { } enabled)
        {
            service.SetEnabled(enabled, now);
        }

        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(
            new AuditEntry(adminId, "SERVICE_UPDATED", service.Id, Reason(request.Reason, "Service changed"), Describe(biller, service)), ct);
        return View(biller, service);
    }

    private IQueryable<Biller> Billers(bool tracked = false)
    {
        var query = db.Billers.Include(b => b.Services).ThenInclude(s => s.Fields).AsSplitQuery();
        return tracked ? query : query.AsNoTracking();
    }

    private Task<Biller?> FindBillerAsync(string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return Billers(tracked: true).FirstOrDefaultAsync(b => b.Code == normalized, ct);
    }

    private Error? CheckService(ServiceDefinition definition)
    {
        if (definition is null)
        {
            return Error.Validation("A service is missing.");
        }

        if (Required(definition.Name, "service name", 100) is { } nameError)
        {
            return nameError;
        }

        if (definition.AmountEntry is not { } entry || !Enum.IsDefined(entry))
        {
            return Error.Validation("amountEntry is required: BillerSetsAmount or CustomerEntersAmount.");
        }

        if (definition.MinAmount is not { } min || definition.MaxAmount is not { } max)
        {
            return Error.Validation("minAmount and maxAmount are required.");
        }

        if (CheckRange(min, max) is { } rangeError)
        {
            return rangeError;
        }

        if (definition.Fields is not { Count: > 0 })
        {
            return Error.Validation("A service needs at least one input field.");
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in definition.Fields)
        {
            if (field is null || field.Key is null || !FieldKeyFormat().IsMatch(field.Key))
            {
                return Error.Validation("Each field needs a key of letters and digits, starting with a letter, e.g. meterNumber.");
            }

            if (!keys.Add(field.Key))
            {
                return Error.Validation($"The field key '{field.Key}' is used twice.");
            }

            if (Required(field.Label, "field label", 100) is { } labelError)
            {
                return labelError;
            }

            if (string.IsNullOrWhiteSpace(field.Pattern) || field.Pattern.Length > 200 || !IsValidPattern(field.Pattern))
            {
                return Error.Validation($"The pattern of field '{field.Key}' is not a valid regular expression.");
            }
        }

        return null;
    }

    /// <summary>D-02: a service range can only narrow the global range.</summary>
    private Error? CheckRange(decimal min, decimal max)
    {
        if (decimal.Round(min, 2) != min || decimal.Round(max, 2) != max)
        {
            return Error.Validation("Amounts have at most 2 decimals.");
        }

        var global = globalRange.Value;
        if (min < global.Min || max > global.Max)
        {
            return CatalogErrors.RangeOutsideGlobal(global.Min, global.Max);
        }

        return min > max ? Error.Validation("minAmount must not be above maxAmount.") : null;
    }

    private static BillerService AddService(Biller biller, ServiceDefinition definition, DateTimeOffset now) =>
        biller.AddService(
            definition.Name!.Trim(),
            definition.AmountEntry!.Value,
            definition.MinAmount!.Value,
            definition.MaxAmount!.Value,
            definition.Fields!.Select(f => (f.Key!, f.Label!.Trim(), f.Pattern!)),
            now);

    private static bool IsValidPattern(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.None, _patternTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static Error? Required(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength
            ? Error.Validation($"{name} is required, at most {maxLength} characters.")
            : null;

    private static string Reason(string? reason, string fallback) =>
        string.IsNullOrWhiteSpace(reason) ? fallback : reason.Trim();

    private static BillerView ToView(Biller biller) => new(
        biller.Id,
        biller.Code,
        biller.Name,
        biller.Category,
        biller.Enabled,
        biller.Services.OrderBy(s => s.Name).Select(s => View(biller, s)).ToList());

    internal static ServiceView View(Biller biller, BillerService service) => new(
        service.Id,
        biller.Code,
        biller.Name,
        service.Name,
        biller.Category,
        service.AmountEntry,
        service.MinAmount,
        service.MaxAmount,
        service.Enabled,
        service.Fields.OrderBy(f => f.Position).Select(f => new ServiceField(f.Key, f.Label, f.Pattern)).ToList());

    private static string Describe(Biller biller) =>
        $"{biller.Code} ({biller.Name}, {biller.Category}), enabled: {biller.Enabled}";

    private static string Describe(Biller biller, BillerService service) => string.Create(
        CultureInfo.InvariantCulture,
        $"{biller.Code}/{service.Name}: {service.MinAmount:0.00}-{service.MaxAmount:0.00} EGP, enabled: {service.Enabled}");

    [GeneratedRegex("^[a-z][a-z0-9-]{1,29}$")]
    private static partial Regex BillerCodeFormat();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,39}$")]
    private static partial Regex FieldKeyFormat();
}
