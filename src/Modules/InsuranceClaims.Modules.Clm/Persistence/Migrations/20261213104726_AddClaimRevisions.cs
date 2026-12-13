using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.AddColumn<string>(
                name: "RevisionReason",
                schema: "dbo",
                table: "Clm_ClaimVersion",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimVersion_RevisionReason",
                schema: "dbo",
                table: "Clm_ClaimVersion",
                sql: "([VersionNumber] = 1 AND [RevisionReason] IS NULL)\nOR ([VersionNumber] > 1 AND [RevisionReason] IS NOT NULL AND LEN([RevisionReason]) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "[State] IN ('Draft','Cancelled','Submitted','UnderReview','Accepted','RequiresCorrection',\n    'AwaitingReassessment','CorrectableRejection','FinalRejection','Revising')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimVersion WHERE VersionNumber > 1)
                    THROW 51000, 'Cannot downgrade after a claim revision has been recorded.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimVersion_RevisionReason",
                schema: "dbo",
                table: "Clm_ClaimVersion");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropColumn(
                name: "RevisionReason",
                schema: "dbo",
                table: "Clm_ClaimVersion");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "[State] IN ('Draft','Cancelled','Submitted','UnderReview','Accepted','RequiresCorrection',\n    'AwaitingReassessment','CorrectableRejection','FinalRejection')");
        }
    }
}
