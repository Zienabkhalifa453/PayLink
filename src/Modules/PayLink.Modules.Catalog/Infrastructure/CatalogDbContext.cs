using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Contracts.Catalog;
using PayLink.Modules.Catalog.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Catalog.Infrastructure;

/// <summary>
/// The Biller Catalog's tables, with the "catalog_" prefix: catalog_billers, catalog_services, catalog_service_fields.
/// Other modules never read them: Payments asks through <see cref="IBillerCatalog"/>.
/// </summary>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public const string Schema = "catalog";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    public DbSet<Biller> Billers => Set<Biller>();

    public DbSet<BillerService> Services => Set<BillerService>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        // Ids are made in code (Guid.NewGuid), never by the database. Saying so lets EF insert a service
        // added to a biller it already tracks; otherwise it would try to UPDATE a row that doesn't exist.
        modelBuilder.Entity<Biller>(biller =>
        {
            biller.Property(b => b.Id).ValueGeneratedNever();
            biller.Property(b => b.Code).HasMaxLength(30);
            biller.HasIndex(b => b.Code).IsUnique();
            biller.Property(b => b.Name).HasMaxLength(100);

            // The default collation ignores case, so "AquaCo" and "aquaco" are the same name.
            biller.HasIndex(b => b.Name).IsUnique();
            biller.Property(b => b.Category).HasConversion<string>().HasMaxLength(20);
            biller.HasMany(b => b.Services).WithOne().HasForeignKey(s => s.BillerId).OnDelete(DeleteBehavior.Restrict);
            biller.HasData(SeedCatalog.Billers);
        });

        modelBuilder.Entity<BillerService>(service =>
        {
            service.Property(s => s.Id).ValueGeneratedNever();
            service.Property(s => s.Name).HasMaxLength(100);
            service.Property(s => s.AmountEntry).HasConversion<string>().HasMaxLength(30);
            service.Property(s => s.MinAmount).HasPrecision(18, 2);
            service.Property(s => s.MaxAmount).HasPrecision(18, 2);
            service.HasMany(s => s.Fields).WithOne().HasForeignKey(f => f.ServiceId).OnDelete(DeleteBehavior.Cascade);
            service.HasData(SeedCatalog.Services);
        });

        modelBuilder.Entity<ServiceInputField>(field =>
        {
            field.ToTable("service_fields");
            field.Property(f => f.Id).ValueGeneratedNever();
            field.Property(f => f.Key).HasMaxLength(40);
            field.Property(f => f.Label).HasMaxLength(100);
            field.Property(f => f.Pattern).HasMaxLength(200);
            field.HasIndex(f => new { f.ServiceId, f.Key }).IsUnique();
            field.HasData(SeedCatalog.Fields);
        });
    }
}

/// <summary>
/// The three billers of the brief (§2.4), created by the first migration. Fixed ids, so demos and
/// scripts can name a service. Ranges start at the global range (§2.6); admins may narrow them.
/// </summary>
public static class SeedCatalog
{
    public static readonly Guid ElectroCoServiceId = new("5e000000-0000-4000-8000-000000000001");
    public static readonly Guid AquaCoServiceId = new("5e000000-0000-4000-8000-000000000002");
    public static readonly Guid TopUpNetServiceId = new("5e000000-0000-4000-8000-000000000003");

    private static readonly Guid _electroCoId = new("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid _aquaCoId = new("b0000000-0000-4000-8000-000000000002");
    private static readonly Guid _topUpNetId = new("b0000000-0000-4000-8000-000000000003");
    private static readonly DateTimeOffset _seeded = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    internal static object[] Billers =>
    [
        Biller(_electroCoId, "electroco", "ElectroCo", BillerCategory.Electricity),
        Biller(_aquaCoId, "aquaco", "AquaCo", BillerCategory.Water),
        Biller(_topUpNetId, "topupnet", "TopUpNet", BillerCategory.Mobile),
    ];

    internal static object[] Services =>
    [
        Service(ElectroCoServiceId, _electroCoId, "Electricity bill", AmountEntry.BillerSetsAmount),
        Service(AquaCoServiceId, _aquaCoId, "Water bill", AmountEntry.BillerSetsAmount),
        Service(TopUpNetServiceId, _topUpNetId, "Mobile top-up", AmountEntry.CustomerEntersAmount),
    ];

    internal static object[] Fields =>
    [
        Field("f0000000-0000-4000-8000-000000000001", ElectroCoServiceId, "meterNumber", "Meter number", "^[0-9]{11}$"),
        Field("f0000000-0000-4000-8000-000000000002", AquaCoServiceId, "accountNumber", "Account number", "^[0-9]{10}$"),
        Field("f0000000-0000-4000-8000-000000000003", TopUpNetServiceId, "phoneNumber", "Phone number", "^01[0125][0-9]{8}$"),
    ];

    private static object Biller(Guid id, string code, string name, BillerCategory category) =>
        new { Id = id, Code = code, Name = name, Category = category, Enabled = true, CreatedAt = _seeded, UpdatedAt = _seeded };

    private static object Service(Guid id, Guid billerId, string name, AmountEntry amountEntry) => new
    {
        Id = id,
        BillerId = billerId,
        Name = name,
        AmountEntry = amountEntry,
        MinAmount = 5.00m,
        MaxAmount = 10000.00m,
        Enabled = true,
        UpdatedAt = _seeded,
    };

    private static object Field(string id, Guid serviceId, string key, string label, string pattern) =>
        new { Id = new Guid(id), ServiceId = serviceId, Position = 1, Key = key, Label = label, Pattern = pattern };
}

/// <summary>Used only by the "dotnet ef" tool to build the model when adding a migration; it never connects.</summary>
internal sealed class CatalogDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new CatalogDbContext(options.Options);
    }
}
