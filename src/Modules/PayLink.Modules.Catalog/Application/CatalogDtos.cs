using PayLink.Contracts.Catalog;

namespace PayLink.Modules.Catalog.Application;

/// <param name="Enabled">Default true. A biller can only be enabled if PayLink has an integration for it (US-5.04).</param>
/// <param name="Reason">Kept in the audit record (FR-25).</param>
public sealed record AddBillerRequest(
    string? Code,
    string? Name,
    BillerCategory? Category,
    IReadOnlyList<ServiceDefinition>? Services,
    bool? Enabled = null,
    string? Reason = null);

public sealed record ServiceDefinition(
    string? Name,
    AmountEntry? AmountEntry,
    decimal? MinAmount,
    decimal? MaxAmount,
    IReadOnlyList<FieldDefinition>? Fields,
    string? Reason = null);

/// <param name="Key">The name the client sends, e.g. meterNumber.</param>
/// <param name="Pattern">A regular expression, e.g. ^[0-9]{11}$.</param>
public sealed record FieldDefinition(string? Key, string? Label, string? Pattern);

/// <summary>Only the fields that are sent change.</summary>
public sealed record UpdateBillerRequest(string? Name = null, bool? Enabled = null, string? Reason = null);

/// <summary>Only the fields that are sent change. A new range applies to new Quotes only (US-2.02 AC3).</summary>
public sealed record UpdateServiceRequest(
    string? Name = null,
    decimal? MinAmount = null,
    decimal? MaxAmount = null,
    bool? Enabled = null,
    string? Reason = null);

public sealed record BillerView(
    Guid Id,
    string Code,
    string Name,
    BillerCategory Category,
    bool Enabled,
    IReadOnlyList<ServiceView> Services);

public sealed record ServiceView(
    Guid Id,
    string BillerCode,
    string BillerName,
    string Name,
    BillerCategory Category,
    AmountEntry AmountEntry,
    decimal MinAmount,
    decimal MaxAmount,
    bool Enabled,
    IReadOnlyList<ServiceField> Fields);
