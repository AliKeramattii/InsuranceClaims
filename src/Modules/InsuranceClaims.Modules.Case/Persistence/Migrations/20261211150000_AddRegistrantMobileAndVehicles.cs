using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddRegistrantMobileAndVehicles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RegistrantMobile",
                schema: "dbo",
                table: "Case_CaseRecord",
                type: "varchar(11)",
                unicode: false,
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Case_CaseRecord_RegistrantMobile",
                schema: "dbo",
                table: "Case_CaseRecord",
                sql: "[RegistrantMobile] IS NULL OR [RegistrantMobile] LIKE '09[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");

            migrationBuilder.CreateTable(
                name: "Case_CaseVehicle",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    VehicleModel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseVehicle", x => new { x.OwnerTenantId, x.CaseId, x.VehicleId });
                    table.CheckConstraint("CK_Case_CaseVehicle_Shape", "[Position] BETWEEN 1 AND 10 AND LEN([VehicleModel]) > 0");
                    table.ForeignKey(
                        name: "FK_Case_CaseVehicle_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_CaseVehicle_OwnerTenantId_CaseId_Position",
                schema: "dbo",
                table: "Case_CaseVehicle",
                columns: new[] { "OwnerTenantId", "CaseId", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_CaseVehicle",
                schema: "dbo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Case_CaseRecord_RegistrantMobile",
                schema: "dbo",
                table: "Case_CaseRecord");

            migrationBuilder.DropColumn(
                name: "RegistrantMobile",
                schema: "dbo",
                table: "Case_CaseRecord");
        }
    }
}
