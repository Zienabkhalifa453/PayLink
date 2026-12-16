using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Reconciliation.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Reconciliation.Infrastructure;

/// <summary>The Reconciliation module's own tables, with the "reconciliation_" prefix: runs and findings.</summary>
public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options)
{
    public const string Schema = "reconciliation";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    public DbSet<ReconciliationRun> Runs => Set<ReconciliationRun>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<ReconciliationRun>(run =>
        {
            run.ToTable("runs");
            run.Property(r => r.Id).ValueGeneratedNever();
            run.Property(r => r.BillerCode).HasMaxLength(30);
            run.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);

            // "Is this biller's day already reconciled?" and the staff list.
            run.HasIndex(r => new { r.BillerCode, r.BusinessDate, r.Status });

            run.HasMany(r => r.Findings).WithOne().HasForeignKey(f => f.RunId).OnDelete(DeleteBehavior.Cascade);
            run.Navigation(r => r.Findings).HasField("_findings").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<ReconciliationFinding>(finding =>
        {
            finding.ToTable("findings");
            finding.Property(f => f.Id).ValueGeneratedNever();
            finding.Property(f => f.Type).HasMaxLength(30);
            finding.Property(f => f.Reference).HasMaxLength(40);
            finding.Property(f => f.PayLinkStatus).HasMaxLength(20);
            finding.Property(f => f.PayLinkAmount).HasPrecision(18, 2);
            finding.Property(f => f.BillerAmount).HasPrecision(18, 2);
            finding.Property(f => f.BillerReference).HasMaxLength(60);
            finding.Property(f => f.Outcome).HasMaxLength(20);

            // Support's work list: open flags by type, and "what did reconciliation say about this payment?".
            finding.HasIndex(f => f.Type);
            finding.HasIndex(f => f.PaymentId);
        });
    }
}

/// <summary>Lets "dotnet ef migrations add" build the model without starting the API.</summary>
internal sealed class ReconciliationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ReconciliationDbContext>
{
    public ReconciliationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ReconciliationDbContext>();
        ReconciliationDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new ReconciliationDbContext(options.Options);
    }
}
