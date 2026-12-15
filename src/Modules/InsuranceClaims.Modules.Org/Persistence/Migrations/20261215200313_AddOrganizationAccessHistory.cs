using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddOrganizationAccessHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Org_OrganizationAccessChange",
                schema: "dbo",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccessState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionReference = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    OrganizationVersion = table.Column<byte[]>(type: "binary(8)", nullable: false),
                    SuspensionKind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_OrganizationAccessChange", x => new { x.OrganizationId, x.ChangeId });
                    table.CheckConstraint("CK_Org_OrganizationAccessChange_Kind", "[SuspensionKind] IN ('Commercial','Security')");
                    table.CheckConstraint("CK_Org_OrganizationAccessChange_OccurredAt_Utc", "DATEPART(tzoffset, [OccurredAt]) = 0");
                    table.CheckConstraint("CK_Org_OrganizationAccessChange_State", "[AccessState] IN ('Active','Suspended')");
                    table.ForeignKey(
                        name: "FK_Org_OrganizationAccessChange_Org_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "Org_OrganizationAccessChange", schema: "dbo");
        }
    }
}
