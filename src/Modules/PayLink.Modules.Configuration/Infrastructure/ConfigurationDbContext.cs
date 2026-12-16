using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Configuration.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Configuration.Infrastructure;

/// <summary>The Configuration module's own table, with the "configuration_" prefix: configuration_setting_versions.</summary>
public sealed class ConfigurationDbContext(DbContextOptions<ConfigurationDbContext> options) : DbContext(options)
{
    public const string Schema = "configuration";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    public DbSet<SettingVersion> SettingVersions => Set<SettingVersion>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<SettingVersion>(version =>
        {
            version.ToTable("setting_versions");
            version.Property(v => v.Id).ValueGeneratedOnAdd();
            version.Property(v => v.Key).HasMaxLength(80);
            version.Property(v => v.Value).HasMaxLength(100);
            version.Property(v => v.PreviousValue).HasMaxLength(100);
            version.Property(v => v.Reason).HasMaxLength(500);

            // One version number per key: two admins saving at once cannot both write version n.
            version.HasIndex(v => new { v.Key, v.Version }).IsUnique();
        });
    }
}

/// <summary>Lets "dotnet ef migrations add" build the model without starting the API.</summary>
internal sealed class ConfigurationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ConfigurationDbContext>
{
    public ConfigurationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ConfigurationDbContext>();
        ConfigurationDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new ConfigurationDbContext(options.Options);
    }
}
