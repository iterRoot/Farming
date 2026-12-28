using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kamnttra.Migrations
{
    /// <inheritdoc />
    public partial class AddPbaLineFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PBA1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PBA1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PBA1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PBA1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PBA1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PBA1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PBA1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PBA1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PBA1");
        }
    }
}
