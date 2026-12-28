using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kamnttra.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseLineFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PPQ1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PPQ1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PPQ1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PPQ1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PPQ1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PPQ1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PPQ1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PPO1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PPO1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PPO1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PPO1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PPO1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PPO1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PPO1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PGT1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PGT1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PGT1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PGT1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PGT1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PGT1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PGT1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PGR1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PGR1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PGR1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PGR1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PGR1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PGR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PGR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PAR1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PAR1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PAR1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PAR1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PAR1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PAR1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PAR1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PAI1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PAI1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PAI1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PAI1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PAI1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PAI1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PAI1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Branch",
                table: "PAC1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension1",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension2",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension3",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension4",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Dimension5",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "PAC1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountSum",
                table: "PAC1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DocCurrency",
                table: "PAC1",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FreeText",
                table: "PAC1",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossProfit",
                table: "PAC1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemCost",
                table: "PAC1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Remark",
                table: "PAC1",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomCode",
                table: "PAC1",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UomName",
                table: "PAC1",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Vat",
                table: "PAC1",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatSum",
                table: "PAC1",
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
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PPQ1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PPO1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PGT1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PGR1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PAR1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PAI1");

            migrationBuilder.DropColumn(
                name: "Branch",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Dimension1",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Dimension2",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Dimension3",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Dimension4",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Dimension5",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "DiscountSum",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "DocCurrency",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "FreeText",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "GrossProfit",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "ItemCost",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Remark",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "UomCode",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "UomName",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "Vat",
                table: "PAC1");

            migrationBuilder.DropColumn(
                name: "VatSum",
                table: "PAC1");
        }
    }
}
