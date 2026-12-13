using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimReviewWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_Cancellation",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Clm_ClaimReferral_OwnerTenantId_ReferralId",
                schema: "dbo",
                table: "Clm_ClaimReferral",
                columns: new[] { "OwnerTenantId", "ReferralId" });

            migrationBuilder.CreateTable(
                name: "Clm_ClaimReviewEvent",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferralId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimReviewEvent", x => new { x.OwnerTenantId, x.ReferralId, x.Sequence });
                    table.CheckConstraint("CK_Clm_ClaimReviewEvent_OccurredAt_Utc", "DATEPART(tzoffset, [OccurredAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimReviewEvent_Outcome", "([Sequence] = 1 AND [Outcome] = 'UnderReview' AND [Reason] IS NULL)\nOR ([Sequence] = 2 AND ([Outcome] = 'Accepted'\n    OR ([Outcome] IN ('RequiresCorrection','AwaitingReassessment','CorrectableRejection','FinalRejection')\n        AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)))");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReviewEvent_Clm_ClaimReferral_OwnerTenantId_ReferralId",
                        columns: x => new { x.OwnerTenantId, x.ReferralId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimReferral",
                        principalColumns: new[] { "OwnerTenantId", "ReferralId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReviewEvent_Iam_Account",
                        column: x => x.ActorAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_Cancellation",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "([State] <> 'Cancelled' AND [CancellationReason] IS NULL)\nOR ([State] = 'Cancelled' AND [CancellationReason] IS NOT NULL AND LEN([CancellationReason]) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "[State] IN ('Draft','Cancelled','Submitted','UnderReview','Accepted','RequiresCorrection',\n    'AwaitingReassessment','CorrectableRejection','FinalRejection')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimReviewEvent)
                    OR EXISTS (SELECT 1 FROM dbo.Clm_ClaimRequest WHERE State NOT IN ('Draft','Cancelled'))
                    THROW 51000, 'Cannot downgrade after a claim submission or review has been recorded.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimReviewEvent",
                schema: "dbo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_Cancellation",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Clm_ClaimReferral_OwnerTenantId_ReferralId",
                schema: "dbo",
                table: "Clm_ClaimReferral");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_Cancellation",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "([State] = 'Draft' AND [CancellationReason] IS NULL)\nOR ([State] = 'Cancelled' AND [CancellationReason] IS NOT NULL AND LEN([CancellationReason]) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "[State] IN ('Draft','Cancelled')");
        }
    }
}
