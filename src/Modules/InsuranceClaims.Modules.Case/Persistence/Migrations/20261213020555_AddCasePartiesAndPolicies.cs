using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCasePartiesAndPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_CaseInsurancePolicy",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Side = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Coverage = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    InsurerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PolicyNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseInsurancePolicy", x => new { x.OwnerTenantId, x.CaseId, x.Side, x.Coverage });
                    table.CheckConstraint("CK_Case_CaseInsurancePolicy_Slot", "[Side] IN ('InjuredParty','AtFaultParty') AND [Coverage] IN ('ThirdParty','Body')");
                    table.ForeignKey(
                        name: "FK_Case_CaseInsurancePolicy_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Case_CaseParty",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Mobile = table.Column<string>(type: "varchar(11)", unicode: false, maxLength: 11, nullable: true),
                    Side = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    VehiclePosition = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseParty", x => new { x.OwnerTenantId, x.CaseId, x.PartyId });
                    table.CheckConstraint("CK_Case_CaseParty_Mobile", "[Mobile] IS NULL OR [Mobile] LIKE '09[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
                    table.CheckConstraint("CK_Case_CaseParty_Shape", "[Position] BETWEEN 1 AND 20 AND ([VehiclePosition] IS NULL OR [VehiclePosition] BETWEEN 1 AND 2)");
                    table.CheckConstraint("CK_Case_CaseParty_Side", "[Side] IS NULL OR [Side] IN ('InjuredParty','AtFaultParty')");
                    table.ForeignKey(
                        name: "FK_Case_CaseParty_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Case_CasePartyRole",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CasePartyRole", x => new { x.OwnerTenantId, x.CaseId, x.PartyId, x.Role });
                    table.CheckConstraint("CK_Case_CasePartyRole_Role", "[Role] IN ('Driver','Owner','Injured','Pedestrian','PropertyOwner','Representative')");
                    table.ForeignKey(
                        name: "FK_Case_CasePartyRole_Case_CaseParty_OwnerTenantId_CaseId_PartyId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.PartyId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseParty",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "PartyId" },
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_CaseInsurancePolicy",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Case_CasePartyRole",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Case_CaseParty",
                schema: "dbo");
        }
    }
}
