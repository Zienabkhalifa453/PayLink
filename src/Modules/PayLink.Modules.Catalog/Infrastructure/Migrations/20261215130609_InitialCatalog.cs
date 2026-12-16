using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PayLink.Modules.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.AlterDatabase()
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "billers",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    code = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    category = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billers", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "services",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    biller_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    amount_entry = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    min_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    max_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_services", x => x.id);
                    table.ForeignKey(
                        name: "fk_services_billers_biller_id",
                        column: x => x.biller_id,
                        principalSchema: "catalog",
                        principalTable: "billers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "service_fields",
                schema: "catalog",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    service_id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    position = table.Column<int>(type: "int", nullable: false),
                    key = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    label = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    pattern = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_fields", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_fields_services_service_id",
                        column: x => x.service_id,
                        principalSchema: "catalog",
                        principalTable: "services",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "billers",
                columns: new[] { "id", "category", "code", "created_at", "enabled", "name", "updated_at" },
                values: new object[,]
                {
                    { new Guid("b0000000-0000-4000-8000-000000000001"), "Electricity", "electroco", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "ElectroCo", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("b0000000-0000-4000-8000-000000000002"), "Water", "aquaco", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "AquaCo", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("b0000000-0000-4000-8000-000000000003"), "Mobile", "topupnet", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "TopUpNet", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "services",
                columns: new[] { "id", "amount_entry", "biller_id", "enabled", "max_amount", "min_amount", "name", "updated_at" },
                values: new object[,]
                {
                    { new Guid("5e000000-0000-4000-8000-000000000001"), "BillerSetsAmount", new Guid("b0000000-0000-4000-8000-000000000001"), true, 10000.00m, 5.00m, "Electricity bill", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("5e000000-0000-4000-8000-000000000002"), "BillerSetsAmount", new Guid("b0000000-0000-4000-8000-000000000002"), true, 10000.00m, 5.00m, "Water bill", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("5e000000-0000-4000-8000-000000000003"), "CustomerEntersAmount", new Guid("b0000000-0000-4000-8000-000000000003"), true, 10000.00m, 5.00m, "Mobile top-up", new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "service_fields",
                columns: new[] { "id", "key", "label", "pattern", "position", "service_id" },
                values: new object[,]
                {
                    { new Guid("f0000000-0000-4000-8000-000000000001"), "meterNumber", "Meter number", "^[0-9]{11}$", 1, new Guid("5e000000-0000-4000-8000-000000000001") },
                    { new Guid("f0000000-0000-4000-8000-000000000002"), "accountNumber", "Account number", "^[0-9]{10}$", 1, new Guid("5e000000-0000-4000-8000-000000000002") },
                    { new Guid("f0000000-0000-4000-8000-000000000003"), "phoneNumber", "Phone number", "^01[0125][0-9]{8}$", 1, new Guid("5e000000-0000-4000-8000-000000000003") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_billers_code",
                schema: "catalog",
                table: "billers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billers_name",
                schema: "catalog",
                table: "billers",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_fields_service_id_key",
                schema: "catalog",
                table: "service_fields",
                columns: new[] { "service_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_services_biller_id",
                schema: "catalog",
                table: "services",
                column: "biller_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "service_fields",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "services",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "billers",
                schema: "catalog");
        }
    }
}
