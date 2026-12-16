using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Payments.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Payments.Infrastructure;

/// <summary>
/// The Payment Processing tables, with the "payments_" prefix. Other modules never read them:
/// they learn about payments from the PaymentCompleted and PaymentFailed events.
/// </summary>
public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string Schema = "payments";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    /// <summary>Case- and accent-sensitive text, for keys the client chooses ("abc" and "ABC" are different keys).</summary>
    private const string ExactCollation = "utf8mb4_0900_bin";

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<PaymentRequestKey> RequestKeys => Set<PaymentRequestKey>();

    public DbSet<PaymentFollowUp> FollowUps => Set<PaymentFollowUp>();

    public DbSet<BillerAnswerRecord> BillerAnswers => Set<BillerAnswerRecord>();

    public DbSet<PayerLock> PayerLocks => Set<PayerLock>();

    /// <summary>US-9.03: Reversals of Completed payments.</summary>
    public DbSet<Reversal> Reversals => Set<Reversal>();

    /// <summary>ADR-004: events saved with the change that caused them, sent afterwards by the relay.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        // Ids are made in code (Guid.NewGuid), never by the database.
        modelBuilder.Entity<Payment>(payment =>
        {
            payment.ToTable("bill_payments");
            payment.Property(p => p.Id).ValueGeneratedNever();
            payment.Property(p => p.Reference).HasMaxLength(40);
            payment.HasIndex(p => p.Reference).IsUnique();
            payment.Property(p => p.BillerCode).HasMaxLength(30);
            payment.Property(p => p.AccountNumber).HasMaxLength(40);
            payment.Property(p => p.Amount).HasPrecision(18, 2);
            payment.Property(p => p.Fee).HasPrecision(18, 2);
            payment.Property(p => p.Total).HasPrecision(18, 2);
            payment.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            payment.Property(p => p.FailureCode).HasMaxLength(60);
            payment.Property(p => p.FailureReason).HasMaxLength(300);
            payment.Property(p => p.BillerReference).HasMaxLength(60);
            payment.HasIndex(p => new { p.CustomerId, p.CreatedAt });
            payment.HasIndex(p => p.BillerReference);

            // FR-20: the status history, one row per transition, kept with its payment.
            payment.OwnsMany(p => p.History, history =>
            {
                history.ToTable("status_history");
                history.WithOwner().HasForeignKey("PaymentId");
                history.Property<long>("Id");
                history.HasKey("Id");
                history.Property(h => h.From).HasConversion<string>().HasMaxLength(20);
                history.Property(h => h.To).HasConversion<string>().HasMaxLength(20);
                history.Property(h => h.Reason).HasMaxLength(300);
            });
            payment.Navigation(p => p.History).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Quote>(quote =>
        {
            quote.Property(q => q.Id).ValueGeneratedNever();
            quote.Property(q => q.BillerCode).HasMaxLength(30);
            quote.Property(q => q.BillerName).HasMaxLength(100);
            quote.Property(q => q.ServiceName).HasMaxLength(100);
            quote.Property(q => q.Category).HasConversion<string>().HasMaxLength(20);
            quote.Property(q => q.AccountNumber).HasMaxLength(40);
            quote.Property(q => q.Amount).HasPrecision(18, 2);
            quote.Property(q => q.Fee).HasPrecision(18, 2);
            quote.Property(q => q.Total).HasPrecision(18, 2);
            quote.Property(q => q.ServiceMinAmount).HasPrecision(18, 2);
            quote.Property(q => q.ServiceMaxAmount).HasPrecision(18, 2);
            quote.HasIndex(q => q.CustomerId);

            // One payment per Quote, even when two requests race (many NULLs are allowed).
            quote.HasIndex(q => q.PaymentId).IsUnique();
        });

        modelBuilder.Entity<PaymentRequestKey>(key =>
        {
            key.ToTable("idempotency_keys");
            key.HasKey(k => new { k.ActorId, k.Key });
            key.Property(k => k.Key).HasMaxLength(100).UseCollation(ExactCollation);
        });

        modelBuilder.Entity<PaymentFollowUp>(followUp =>
        {
            followUp.HasKey(f => f.PaymentId);
            followUp.Property(f => f.PaymentId).ValueGeneratedNever();
            followUp.Property(f => f.Reference).HasMaxLength(40);
            followUp.Property(f => f.BillerCode).HasMaxLength(30);
            followUp.HasIndex(f => f.AnswerDueAt);
            followUp.HasIndex(f => f.NextRequeryAt);
        });

        modelBuilder.Entity<Reversal>(reversal =>
        {
            reversal.Property(r => r.Id).ValueGeneratedNever();
            reversal.Property(r => r.Reference).HasMaxLength(40);
            reversal.HasIndex(r => r.Reference).IsUnique();
            reversal.HasIndex(r => r.PaymentId).IsUnique();
            reversal.Property(r => r.PaymentReference).HasMaxLength(40);
            reversal.Property(r => r.Amount).HasPrecision(18, 2);
            reversal.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            reversal.HasIndex(r => new { r.Status, r.RequestedAt });
            reversal.Property(r => r.Reason).HasMaxLength(300);
            reversal.Property(r => r.DecisionNote).HasMaxLength(300);
        });

        modelBuilder.Entity<BillerAnswerRecord>(answer =>
        {
            answer.Property(a => a.Id).ValueGeneratedNever();
            answer.Property(a => a.Source).HasConversion<string>().HasMaxLength(20);
            answer.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
            answer.Property(a => a.Effect).HasConversion<string>().HasMaxLength(20);
            answer.Property(a => a.BillerReference).HasMaxLength(60);
            answer.Property(a => a.FailureCode).HasMaxLength(60);
            answer.Property(a => a.RawCode).HasMaxLength(60);
            answer.HasIndex(a => a.PaymentId);
            answer.HasIndex(a => a.Effect);
        });

        modelBuilder.Entity<PayerLock>(payer =>
        {
            payer.HasKey(p => p.CustomerId);
            payer.Property(p => p.CustomerId).ValueGeneratedNever();
        });

        // ADR-004. The one table whose id the database gives (auto-increment): it is the sending order.
        modelBuilder.Entity<OutboxMessage>(outbox =>
        {
            outbox.ToTable("outbox_messages");
            outbox.Property(m => m.Id).ValueGeneratedOnAdd();
            outbox.Property(m => m.Type).HasMaxLength(300);
            outbox.Property(m => m.LastError).HasMaxLength(OutboxMessage.MaxErrorLength);
            outbox.HasIndex(m => m.EventId).IsUnique();

            // The relay's question: "which rows are not sent yet, oldest first?"
            outbox.HasIndex(m => new { m.PublishedAt, m.Id });
        });
    }
}

/// <summary>Used only by the "dotnet ef" tool to build the model when adding a migration; it never connects.</summary>
internal sealed class PaymentsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentsDbContext>();
        PaymentsDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new PaymentsDbContext(options.Options);
    }
}
