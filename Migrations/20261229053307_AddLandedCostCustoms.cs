using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kamnttra.Migrations
{
    /// <inheritdoc />
    public partial class AddLandedCostCustoms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CustomsGroup",
                table: "LDC3",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CustomsRate",
                table: "LDC3",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "CustomsRateSet",
                table: "LDC3",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CustomsValue",
                table: "LDC3",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FobAndIncluded",
                table: "LDC3",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProjectedCustoms",
                table: "LDC3",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ReleaseNo",
                table: "LDC3",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "AllocationBy",
                table: "LDC2",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "CashValue",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldDefaultValue: "CashValue");

            migrationBuilder.AddColumn<bool>(
                name: "IncludeForCustoms",
                table: "LDC2",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualCustoms",
                table: "KLDC",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CustomsAffectsInventory",
                table: "KLDC",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CustomsTotal",
                table: "KLDC",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<string>(
                name: "AllocationBy",
                table: "KLCTYP",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "CashValue",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldDefaultValue: "CashValue");

            migrationBuilder.AddColumn<string>(
                name: "CustomsAllocationAccount",
                table: "KCST",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomsExpenseAccount",
                table: "KCST",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomsGroup",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "CustomsRate",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "CustomsRateSet",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "CustomsValue",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "FobAndIncluded",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "ProjectedCustoms",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "ReleaseNo",
                table: "LDC3");

            migrationBuilder.DropColumn(
                name: "IncludeForCustoms",
                table: "LDC2");

            migrationBuilder.DropColumn(
                name: "ActualCustoms",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "CustomsAffectsInventory",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "CustomsTotal",
                table: "KLDC");

            migrationBuilder.DropColumn(
                name: "CustomsAllocationAccount",
                table: "KCST");

            migrationBuilder.DropColumn(
                name: "CustomsExpenseAccount",
                table: "KCST");

            migrationBuilder.AlterColumn<string>(
                name: "AllocationBy",
                table: "LDC2",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "CashValue",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldDefaultValue: "CashValue");

            migrationBuilder.AlterColumn<string>(
                name: "AllocationBy",
                table: "KLCTYP",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "CashValue",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldDefaultValue: "CashValue");
        }
    }
}
