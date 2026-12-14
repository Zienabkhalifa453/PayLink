using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PayLink.Modules.Accounts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "accounts");

            migrationBuilder.CreateTable(
                name: "audit_records",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    details = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                schema: "accounts",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_records", x => new { x.actor_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    verification_level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    shop_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "account_blocks",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    blocked_by = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lifted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lift_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_account_blocks", x => x.id);
                    table.ForeignKey(
                        name: "fk_account_blocks_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "accounts",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "wallets",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    system_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wallets", x => x.id);
                    table.ForeignKey(
                        name: "fk_wallets_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "accounts",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "holds",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_holds", x => x.id);
                    table.ForeignKey(
                        name: "fk_holds_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalSchema: "accounts",
                        principalTable: "wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledger_entries",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bucket = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ledger_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_ledger_entries_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalSchema: "accounts",
                        principalTable: "wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "top_ups",
                schema: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    agent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_top_ups", x => x.id);
                    table.ForeignKey(
                        name: "fk_top_ups_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalSchema: "accounts",
                        principalTable: "wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "accounts",
                table: "wallets",
                columns: new[] { "id", "created_at", "currency", "owner_id", "system_code" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-00000000c001"), new DateTimeOffset(new DateTime(2026, 12, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "EGP", null, "CARD_CLEARING" },
                    { new Guid("00000000-0000-0000-0000-00000000c002"), new DateTimeOffset(new DateTime(2026, 12, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "EGP", null, "FEE_INCOME" },
                    { new Guid("00000000-0000-0000-0000-00000000c003"), new DateTimeOffset(new DateTime(2026, 12, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "EGP", null, "BILLER_SETTLEMENT" },
                    { new Guid("00000000-0000-0000-0000-00000000c004"), new DateTimeOffset(new DateTime(2026, 12, 14, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "EGP", null, "ADJUSTMENTS" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_account_blocks_user_id",
                schema: "accounts",
                table: "account_blocks",
                column: "user_id",
                unique: true,
                filter: "lifted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_audit_records_at",
                schema: "accounts",
                table: "audit_records",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_records_subject_id",
                schema: "accounts",
                table: "audit_records",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_holds_payment_id",
                schema: "accounts",
                table: "holds",
                column: "payment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_holds_wallet_id",
                schema: "accounts",
                table: "holds",
                column: "wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entries_payment_id",
                schema: "accounts",
                table: "ledger_entries",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entries_transaction_id",
                schema: "accounts",
                table: "ledger_entries",
                column: "transaction_id");

            migrationBuilder.CreateIndex(
                name: "ix_ledger_entries_wallet_id_bucket",
                schema: "accounts",
                table: "ledger_entries",
                columns: new[] { "wallet_id", "bucket" });

            migrationBuilder.CreateIndex(
                name: "ix_top_ups_reference",
                schema: "accounts",
                table: "top_ups",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_top_ups_wallet_id",
                schema: "accounts",
                table: "top_ups",
                column: "wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_phone",
                schema: "accounts",
                table: "users",
                column: "phone",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallets_owner_id",
                schema: "accounts",
                table: "wallets",
                column: "owner_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wallets_system_code",
                schema: "accounts",
                table: "wallets",
                column: "system_code",
                unique: true);

            // Hand-written: the ledger (FR-5, US-1.07) and the audit trail (FR-25) are append-only.
            // The database itself refuses UPDATE, DELETE and TRUNCATE, whatever code or tool tries it.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION accounts.refuse_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '%: % rows cannot be changed or deleted', TG_ARGV[0], TG_TABLE_NAME
                        USING HINT = 'Post a new entry instead, e.g. an ADJUSTMENT.';
                END $$;

                CREATE TRIGGER ledger_entries_append_only
                    BEFORE UPDATE OR DELETE ON accounts.ledger_entries
                    FOR EACH ROW EXECUTE FUNCTION accounts.refuse_change('LEDGER_IMMUTABLE');
                CREATE TRIGGER ledger_entries_no_truncate
                    BEFORE TRUNCATE ON accounts.ledger_entries
                    FOR EACH STATEMENT EXECUTE FUNCTION accounts.refuse_change('LEDGER_IMMUTABLE');

                CREATE TRIGGER audit_records_append_only
                    BEFORE UPDATE OR DELETE ON accounts.audit_records
                    FOR EACH ROW EXECUTE FUNCTION accounts.refuse_change('AUDIT_IMMUTABLE');
                CREATE TRIGGER audit_records_no_truncate
                    BEFORE TRUNCATE ON accounts.audit_records
                    FOR EACH STATEMENT EXECUTE FUNCTION accounts.refuse_change('AUDIT_IMMUTABLE');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS ledger_entries_append_only ON accounts.ledger_entries;
                DROP TRIGGER IF EXISTS ledger_entries_no_truncate ON accounts.ledger_entries;
                DROP TRIGGER IF EXISTS audit_records_append_only ON accounts.audit_records;
                DROP TRIGGER IF EXISTS audit_records_no_truncate ON accounts.audit_records;
                DROP FUNCTION IF EXISTS accounts.refuse_change();
                """);

            migrationBuilder.DropTable(
                name: "account_blocks",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "audit_records",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "holds",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "idempotency_records",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "ledger_entries",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "top_ups",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "wallets",
                schema: "accounts");

            migrationBuilder.DropTable(
                name: "users",
                schema: "accounts");
        }
    }
}
