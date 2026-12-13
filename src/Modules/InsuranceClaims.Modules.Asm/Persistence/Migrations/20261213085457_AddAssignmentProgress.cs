using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddAssignmentProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProgressState",
                schema: "dbo",
                table: "Asm_Assignment",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValue: "Assigned");

            migrationBuilder.Sql("""
                EXEC(N'
                    UPDATE assignment
                    SET ProgressState = ''InProgress''
                    FROM dbo.Asm_Assignment AS assignment
                    WHERE EXISTS (
                        SELECT 1
                        FROM dbo.Asm_ReportVersion AS report
                        WHERE report.OwnerTenantId = assignment.OwnerTenantId
                          AND report.CaseId = assignment.CaseId
                          AND report.AssignmentId = assignment.AssignmentId
                    );');
                """);

            migrationBuilder.CreateTable(
                name: "Asm_AssignmentProgressChange",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BeforeState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    AfterState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asm_AssignmentProgressChange", x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.ChangeId });
                    table.CheckConstraint("CK_Asm_AssignmentProgressChange_OccurredAt_Utc", "DATEPART(tzoffset, [OccurredAt]) = 0");
                    table.CheckConstraint("CK_Asm_AssignmentProgressChange_Transition", "([BeforeState] = 'Assigned' AND [AfterState] = 'InProgress')\r\nOR (([BeforeState] = 'InProgress' AND [AfterState] = 'AwaitingDocuments'\r\n     OR [BeforeState] = 'AwaitingDocuments' AND [AfterState] = 'InProgress')\r\n    AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)");
                    table.ForeignKey(
                        name: "FK_Asm_AssignmentProgressChange_Asm_Assignment_OwnerTenantId_CaseId_AssignmentId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId },
                        principalSchema: "dbo",
                        principalTable: "Asm_Assignment",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Asm_AssignmentProgressChange_Iam_Account",
                        column: x => x.ActorAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asm_Assignment_Progress",
                schema: "dbo",
                table: "Asm_Assignment",
                sql: "[ProgressState] IN ('Assigned','InProgress','AwaitingDocuments')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Asm_AssignmentProgressChange",
                schema: "dbo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asm_Assignment_Progress",
                schema: "dbo",
                table: "Asm_Assignment");

            migrationBuilder.DropColumn(
                name: "ProgressState",
                schema: "dbo",
                table: "Asm_Assignment");
        }
    }
}
