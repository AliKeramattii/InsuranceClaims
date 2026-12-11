using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialCaseSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Case_CaseRecord",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegistrationRoute = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RegisteringAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegisteringOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AccidentKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    LossKind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    AccidentOccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ManualAddress = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseRecord", x => new { x.OwnerTenantId, x.CaseId });
                    table.CheckConstraint("CK_Case_CaseRecord_AccidentOccurredAt_Utc", "DATEPART(tzoffset, [AccidentOccurredAt]) = 0");
                    table.CheckConstraint("CK_Case_CaseRecord_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Case_CaseRecord_DraftNotRegistered", "[State] <> 'Draft' OR [RegisteredAt] IS NULL");
                    table.CheckConstraint("CK_Case_CaseRecord_LossKind", "[LossKind] IS NULL OR [LossKind] IN ('Financial','Bodily','Both')");
                    table.CheckConstraint("CK_Case_CaseRecord_RegisteredAt_Utc", "DATEPART(tzoffset, [RegisteredAt]) = 0");
                    table.CheckConstraint("CK_Case_CaseRecord_Route", "[RegistrationRoute] IN ('Dedicated','Public','InsurerDirect')");
                    table.CheckConstraint("CK_Case_CaseRecord_State", "[State] IN ('Draft','Open','DestinationReview','Duplicate','Cancelled','Closed')");
                });

            migrationBuilder.CreateTable(
                name: "Case_CaseHistory",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangeKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    BeforeState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    AfterState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    BeforeAfterFacts = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseHistory", x => new { x.OwnerTenantId, x.CaseId, x.ChangeId });
                    table.CheckConstraint("CK_Case_CaseHistory_OccurredAt_Utc", "DATEPART(tzoffset, [OccurredAt]) = 0");
                    table.CheckConstraint("CK_Case_CaseHistory_States", "[AfterState] IN ('Draft','Open','DestinationReview','Duplicate','Cancelled','Closed') AND ([BeforeState] IS NULL OR [BeforeState] IN ('Draft','Open','DestinationReview','Duplicate','Cancelled','Closed'))");
                    table.ForeignKey(
                        name: "FK_Case_CaseHistory_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_CaseRecord_OwnerTenantId_State_CreatedAt",
                schema: "dbo",
                table: "Case_CaseRecord",
                columns: new[] { "OwnerTenantId", "State", "CreatedAt" });

            // Cross-module references follow the approved dependency matrix (CASE may depend on IAM and ORG).
            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseRecord_Org_BrokerageTenant_OwnerTenantId",
                schema: "dbo",
                table: "Case_CaseRecord",
                columns: new[] { "OwnerTenantId" },
                principalSchema: "dbo",
                principalTable: "Org_BrokerageTenant",
                principalColumns: new[] { "TenantId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseRecord_Iam_Account_RegisteringAccountId",
                schema: "dbo",
                table: "Case_CaseRecord",
                columns: new[] { "RegisteringAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseRecord_Org_Organization_RegisteringOrganizationId",
                schema: "dbo",
                table: "Case_CaseRecord",
                columns: new[] { "RegisteringOrganizationId" },
                principalSchema: "dbo",
                principalTable: "Org_Organization",
                principalColumns: new[] { "OrganizationId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseHistory_Iam_Account_ActorAccountId",
                schema: "dbo",
                table: "Case_CaseHistory",
                columns: new[] { "ActorAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_CaseHistory",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Case_CaseRecord",
                schema: "dbo");
        }
    }
}
