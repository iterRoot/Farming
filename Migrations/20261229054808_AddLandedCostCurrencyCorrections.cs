using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kamnttra.Migrations
{
    /// <inheritdoc />
    public partial class AddLandedCostCurrencyCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_LandedCost_Status",
                table: "KLDC");

            migrationBuilder.AddColumn<decimal>(
                name: "AmountFC",
                table: "LDC2",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualCustomsFC",
                table: "KLDC",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApCreditNoteId",
                table: "KLDC",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BaseLandedCostId",
                table: "KLDC",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "KLDC",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "USD");

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "KLDC",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "PriceListId",
                table: "KLDC",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_KLDC_BaseLandedCostId",
                table: "KLDC",
                column: "BaseLandedCostId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LandedCost_Status",
                table: "KLDC",
                sql: "\"Status\" IN ('D','O','C')");

            // Existing landed costs were entered in USD: their amounts as entered are the USD amounts.
            migrationBuilder.Sql("UPDATE \"LDC2\" SET \"AmountFC\" = \"Amount\";");
            migrationBuilder.Sql("UPDATE \"KLDC\" SET \"ActualCustomsFC\" = \"ActualCustoms\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_KLDC_BaseLandedCostId",
                table: "KLDC");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LandedCost_Status",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "AmountFC",
                table: "LDC2");

            migrationBuilder.DropColumn(
                name: "ActualCustomsFC",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "ApCreditNoteId",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "BaseLandedCostId",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "PriceListId",
                table: "KLDC");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LandedCost_Status",
                table: "KLDC",
                sql: "\"Status\" IN ('D','O')");
        }
    }
}
