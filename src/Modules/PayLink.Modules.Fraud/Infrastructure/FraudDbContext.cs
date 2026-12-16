using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Fraud.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Fraud.Infrastructure;

/// <summary>The Fraud module's own table, with the "fraud_" prefix: fraud_velocity_blocks.</summary>
public sealed class FraudDbContext(DbContextOptions<FraudDbContext> options) : DbContext(options)
{
    public const string Schema = "fraud";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    public DbSet<VelocityBlock> VelocityBlocks => Set<VelocityBlock>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<VelocityBlock>(block =>
        {
            block.Property(b => b.Id).ValueGeneratedNever();

            // "Is this customer blocked now?" is asked before every payment.
            block.HasIndex(b => new { b.CustomerId, b.BlockedUntil });
        });
    }
}

/// <summary>Lets "dotnet ef migrations add" build the model without starting the API.</summary>
internal sealed class FraudDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FraudDbContext>
{
    public FraudDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FraudDbContext>();
        FraudDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new FraudDbContext(options.Options);
    }
}
