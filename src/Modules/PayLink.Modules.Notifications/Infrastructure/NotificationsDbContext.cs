using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Notifications.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Notifications.Infrastructure;

/// <summary>The Notifications module's own table, with the "notifications_" prefix: notifications_messages.</summary>
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public const string Schema = "notifications";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    public DbSet<Notification> Notifications => Set<Notification>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Notification>(message =>
        {
            message.ToTable("messages");
            message.Property(n => n.Id).ValueGeneratedNever();
            message.Property(n => n.Channel).HasConversion<string>().HasMaxLength(10);
            message.Property(n => n.Status).HasConversion<string>().HasMaxLength(20);
            message.Property(n => n.Recipient).HasMaxLength(20);
            message.Property(n => n.Title).HasMaxLength(100);
            message.Property(n => n.Text).HasMaxLength(500);
            message.Property(n => n.LastError).HasMaxLength(500);

            // The same event twice must not send a second SMS.
            message.HasIndex(n => new { n.EventId, n.Channel }).IsUnique();

            // The retry round: Pending messages that are due.
            message.HasIndex(n => new { n.Status, n.NextAttemptAt });

            // Support's view of one payment, and the customer's own list.
            message.HasIndex(n => n.PaymentId);
            message.HasIndex(n => new { n.CustomerId, n.CreatedAt });
        });
    }
}

/// <summary>Lets "dotnet ef migrations add" build the model without starting the API.</summary>
internal sealed class NotificationsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>();
        NotificationsDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new NotificationsDbContext(options.Options);
    }
}
