using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations;

internal partial class AddClaimPolicySlot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PolicyCoverage", schema: "dbo", table: "Clm_ClaimVersion",
            type: "varchar(32)", unicode: false, maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "PolicySide", schema: "dbo", table: "Clm_ClaimVersion",
            type: "varchar(32)", unicode: false, maxLength: 32, nullable: true);
        migrationBuilder.AddCheckConstraint(
            name: "CK_Clm_ClaimVersion_PolicySlot", schema: "dbo", table: "Clm_ClaimVersion",
            sql: """
                ([PolicySide] IS NULL AND [PolicyCoverage] IS NULL)
                OR ([PolicySide] IS NOT NULL AND [PolicySide] IN ('InjuredParty','AtFaultParty')
                    AND [PolicyCoverage] IS NOT NULL AND [PolicyCoverage] IN ('ThirdParty','Body'))
                """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_Clm_ClaimVersion_PolicySlot", schema: "dbo", table: "Clm_ClaimVersion");
        migrationBuilder.DropColumn(name: "PolicyCoverage", schema: "dbo", table: "Clm_ClaimVersion");
        migrationBuilder.DropColumn(name: "PolicySide", schema: "dbo", table: "Clm_ClaimVersion");
    }
}
