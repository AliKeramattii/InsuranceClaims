using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations;

internal partial class AddVehicleDamageItems : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "DamageItemsJson", schema: "dbo", table: "Asm_ReportVersion",
            type: "nvarchar(max)", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "DamageItemsJson", schema: "dbo", table: "Asm_ReportVersion");
}
