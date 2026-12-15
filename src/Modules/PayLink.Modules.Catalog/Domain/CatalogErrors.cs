using System.Globalization;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Catalog.Domain;

/// <summary>The Biller Catalog's business errors (§4 error codes).</summary>
public static class CatalogErrors
{
    public static readonly Error BillerAlreadyExists =
        Error.Conflict("BILLER_ALREADY_EXISTS", "A biller with this code or name already exists.");

    public static readonly Error BillerNotFound = Error.NotFound("BILLER_NOT_FOUND", "There is no such biller.");

    public static readonly Error ServiceNotFound = Error.NotFound("SERVICE_NOT_FOUND", "There is no such service.");

    public static Error IntegrationMissing(string code) =>
        new("BILLER_INTEGRATION_MISSING", $"PayLink has no integration for biller '{code}', so it cannot be enabled.");

    public static Error RangeOutsideGlobal(decimal min, decimal max) =>
        new("RANGE_OUTSIDE_GLOBAL", string.Create(
            CultureInfo.InvariantCulture,
            $"A service's amount range must stay within the global range {min:0.00} to {max:0.00} EGP."));
}
