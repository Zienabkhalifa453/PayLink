using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PayLink.Modules.Accounts.Domain;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;

namespace PayLink.Modules.Accounts.Infrastructure;

/// <summary>
/// The Accounts module's tables. MySQL has no schemas inside a database, so the module's
/// "accounts" schema becomes a table prefix: accounts_users, accounts_wallets, ...
/// Other modules have their own prefix and DbContext and never read these tables:
/// they go through PayLink.Contracts.
/// </summary>
public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options) : DbContext(options)
{
    public const string Schema = "accounts";

    /// <summary>The MySQL version in docker-compose; fixed, so building the model never needs a connection.</summary>
    public static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4, 0));

    /// <summary>Case- and accent-sensitive text, for keys the client chooses ("abc" and "ABC" are different keys).</summary>
    private const string ExactCollation = "utf8mb4_0900_bin";

    public DbSet<User> Users => Set<User>();

    public DbSet<Wallet> Wallets => Set<Wallet>();

    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    public DbSet<Hold> Holds => Set<Hold>();

    public DbSet<TopUp> TopUps => Set<TopUp>();

    public DbSet<AccountBlock> AccountBlocks => Set<AccountBlock>();

    public DbSet<AuditRecord> AuditRecords => Set<AuditRecord>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    /// <summary>MySQL, snake_case names, the "accounts_" table prefix, and this module's own migrations history table.</summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseMySql(connectionString, ServerVersion, mysql => mysql
                .SchemaBehavior(MySqlSchemaBehavior.Translate, (schema, table) => $"{schema}_{table}")
                .MigrationsHistoryTable($"{Schema}_ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<User>(user =>
        {
            user.Property(u => u.Phone).HasMaxLength(20);
            user.HasIndex(u => u.Phone).IsUnique();
            user.Property(u => u.Name).HasMaxLength(100);
            user.Property(u => u.PasswordHash).HasMaxLength(200);
            user.Property(u => u.Role).HasMaxLength(20);
            user.Property(u => u.VerificationLevel).HasConversion<string>().HasMaxLength(20);
            user.Property(u => u.ShopName).HasMaxLength(100);
        });

        modelBuilder.Entity<Wallet>(wallet =>
        {
            wallet.HasIndex(w => w.OwnerId).IsUnique();
            wallet.HasIndex(w => w.SystemCode).IsUnique();
            wallet.Property(w => w.SystemCode).HasMaxLength(30);
            wallet.Property(w => w.Currency).HasMaxLength(3);
            wallet.HasOne<User>().WithOne().HasForeignKey<Wallet>(w => w.OwnerId).OnDelete(DeleteBehavior.Restrict);
            wallet.HasData(SystemWallets.All.Select(s => new
            {
                s.Id,
                OwnerId = (Guid?)null,
                SystemCode = s.Code,
                Currency = "EGP",
                CreatedAt = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero),
            }));
        });

        modelBuilder.Entity<LedgerEntry>(entry =>
        {
            entry.Property(e => e.Amount).HasPrecision(18, 2);
            entry.Property(e => e.Bucket).HasConversion<string>().HasMaxLength(10);
            entry.Property(e => e.Type).HasConversion<string>().HasMaxLength(30);
            entry.Property(e => e.Reference).HasMaxLength(40);
            entry.HasIndex(e => new { e.WalletId, e.Bucket });
            entry.HasIndex(e => e.TransactionId);
            entry.HasIndex(e => e.PaymentId);
            entry.HasOne<Wallet>().WithMany().HasForeignKey(e => e.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Hold>(hold =>
        {
            hold.Property(h => h.Amount).HasPrecision(18, 2);
            hold.Property(h => h.Status).HasConversion<string>().HasMaxLength(10);
            hold.Property(h => h.Reference).HasMaxLength(40);
            hold.HasIndex(h => h.PaymentId).IsUnique();
            hold.HasOne<Wallet>().WithMany().HasForeignKey(h => h.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TopUp>(topUp =>
        {
            topUp.Property(t => t.Amount).HasPrecision(18, 2);
            topUp.Property(t => t.Method).HasConversion<string>().HasMaxLength(10);
            topUp.Property(t => t.Reference).HasMaxLength(40);
            topUp.HasIndex(t => t.Reference).IsUnique();
            topUp.HasOne<Wallet>().WithMany().HasForeignKey(t => t.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccountBlock>(block =>
        {
            block.Property(b => b.Reason).HasMaxLength(500);
            block.Property(b => b.LiftReason).HasMaxLength(500);
            block.Ignore(b => b.IsActive);

            // At most one active manual block per user, even under concurrent requests.
            // MySQL has no partial index, so a generated column holds user_id only while the block
            // is active (NULL once lifted). A unique index allows many NULLs but one active block per user.
            block.Property<Guid?>("ActiveUserId")
                .HasComputedColumnSql("(case when lifted_at is null then user_id end)", stored: true);
            block.HasIndex("ActiveUserId").IsUnique();
            block.HasOne<User>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditRecord>(audit =>
        {
            audit.Property(a => a.Action).HasMaxLength(60);
            audit.Property(a => a.Reason).HasMaxLength(500);
            audit.HasIndex(a => a.SubjectId);
            audit.HasIndex(a => a.At);
        });

        modelBuilder.Entity<IdempotencyRecord>(record =>
        {
            record.HasKey(r => new { r.ActorId, r.Key });
            record.Property(r => r.Key).HasMaxLength(100).UseCollation(ExactCollation);
            record.Property(r => r.RequestHash).HasMaxLength(64);
        });
    }
}

/// <summary>Used only by the "dotnet ef" tool to build the model when adding a migration; it never connects.</summary>
internal sealed class AccountsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AccountsDbContext>
{
    public AccountsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AccountsDbContext>();
        AccountsDbContext.Configure(options, "Server=localhost;Database=paylink");
        return new AccountsDbContext(options.Options);
    }
}
