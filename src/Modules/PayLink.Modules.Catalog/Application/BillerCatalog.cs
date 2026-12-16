using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Catalog;
using PayLink.Modules.Catalog.Infrastructure;

namespace PayLink.Modules.Catalog.Application;

/// <summary><see cref="IBillerCatalog"/> for other modules: a service with its biller, enabled or not, so the caller can say why it can't be paid.</summary>
internal sealed class BillerCatalog(CatalogDbContext db) : IBillerCatalog
{
    public async Task<CatalogService?> FindServiceAsync(Guid serviceId, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers.AsNoTracking()
            .Include(b => b.Services.Where(s => s.Id == serviceId))
            .ThenInclude(s => s.Fields)
            .FirstOrDefaultAsync(b => b.Services.Any(s => s.Id == serviceId), cancellationToken);
        var service = biller?.Services.SingleOrDefault();
        if (biller is null || service is null)
        {
            return null;
        }

        return new CatalogService(
            service.Id,
            service.Name,
            biller.Code,
            biller.Name,
            biller.Category,
            service.AmountEntry,
            service.MinAmount,
            service.MaxAmount,
            biller.Enabled,
            service.Enabled,
            service.Fields.OrderBy(f => f.Position).Select(f => new ServiceField(f.Key, f.Label, f.Pattern)).ToList());
    }
}
