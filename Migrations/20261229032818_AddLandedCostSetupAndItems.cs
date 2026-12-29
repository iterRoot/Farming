using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Kamnttra.Migrations
{
    /// <inheritdoc />
    public partial class AddLandedCostSetupAndItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "CostType",
                table: "LDC2",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<string>(
                name: "AllocationBy",
                table: "LDC2",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "CashValue");

            migrationBuilder.AddColumn<bool>(
                name: "LandedCostClosed",
                table: "KPGR",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ApInvoiceId",
                table: "KLDC",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillOfLadingNo",
                table: "KLDC",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DueDate",
                table: "KLDC",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FileNo",
                table: "KLDC",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "JournalEntryId",
                table: "KLDC",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JournalRemarks",
                table: "KLDC",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "KLDC",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransportType",
                table: "KLDC",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AllocationAccount",
                table: "KLCTYP",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AllocationBy",
                table: "KLCTYP",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "CashValue");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "KLCTYP",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LDC3",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LandedCostId = table.Column<int>(type: "integer", nullable: false),
                    GoodsReceiptPOId = table.Column<int>(type: "integer", nullable: false),
                    GoodsReceiptPOLineId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ItemName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WhsCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    BasePrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    BaseValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Weight = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Volume = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Allocate = table.Column<bool>(type: "boolean", nullable: false),
                    AllocatedCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Expenditure = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    WhsPrice = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    InventoryValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpensedValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NewItemCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    GuidId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    InActive = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LDC3", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LDC3_KLDC_LandedCostId",
                        column: x => x.LandedCostId,
                        principalTable: "KLDC",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LDC4",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LandedCostId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    FilePath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    ContentType = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    UploadedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GuidId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    InActive = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LDC4", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LDC4_KLDC_LandedCostId",
                        column: x => x.LandedCostId,
                        principalTable: "KLDC",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LDC3_LandedCostId",
                table: "LDC3",
                column: "LandedCostId");

            migrationBuilder.CreateIndex(
                name: "IX_LDC4_LandedCostId",
                table: "LDC4",
                column: "LandedCostId");

            // The five cost types Landed Costs used to hard-code, so existing documents and new ones work
            // before anyone opens the setup. Types a company already added are left as they are.
            migrationBuilder.Sql(@"
INSERT INTO ""KLCTYP"" (""GuidId"", ""Code"", ""Name"", ""AllocationBy"", ""Remarks"", ""Active"", ""CreatedAt"", ""InActive"") VALUES
  (gen_random_uuid(), 'FRT', 'Freight',     'CashValue', 'Transport of the goods to your warehouse', TRUE, NOW(), FALSE),
  (gen_random_uuid(), 'CUS', 'CustomsDuty', 'CashValue', 'Import duty and customs fees',             TRUE, NOW(), FALSE),
  (gen_random_uuid(), 'INS', 'Insurance',   'CashValue', 'Insurance of the shipment',                TRUE, NOW(), FALSE),
  (gen_random_uuid(), 'HND', 'Handling',    'CashValue', 'Loading, unloading and port handling',     TRUE, NOW(), FALSE),
  (gen_random_uuid(), 'OTH', 'Other',       'CashValue', NULL,                                       TRUE, NOW(), FALSE)
ON CONFLICT (""Name"") DO NOTHING;
UPDATE ""KLCTYP"" SET ""Code"" = CASE ""Name""
    WHEN 'Freight' THEN 'FRT' WHEN 'CustomsDuty' THEN 'CUS' WHEN 'Insurance' THEN 'INS'
    WHEN 'Handling' THEN 'HND' WHEN 'Other' THEN 'OTH' END
WHERE ""Code"" IS NULL AND ""Name"" IN ('Freight', 'CustomsDuty', 'Insurance', 'Handling', 'Other');
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LDC3");

            migrationBuilder.DropTable(
                name: "LDC4");

            migrationBuilder.DropColumn(
                name: "AllocationBy",
                table: "LDC2");

            migrationBuilder.DropColumn(
                name: "LandedCostClosed",
                table: "KPGR");

            migrationBuilder.DropColumn(
                name: "ApInvoiceId",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "BillOfLadingNo",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "FileNo",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "JournalEntryId",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "JournalRemarks",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "TransportType",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "AllocationAccount",
                table: "KLCTYP");

            migrationBuilder.DropColumn(
                name: "AllocationBy",
                table: "KLCTYP");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "KLCTYP");

            migrationBuilder.AlterColumn<string>(
                name: "CostType",
                table: "LDC2",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);
        }
    }
}
