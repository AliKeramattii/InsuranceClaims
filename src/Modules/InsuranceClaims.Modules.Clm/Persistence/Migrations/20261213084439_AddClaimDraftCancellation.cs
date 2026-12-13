using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimDraftCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimRequest WHERE State = 'Cancelled')
                    THROW 51000, 'Cannot downgrade claim drafts while cancelled requests exist.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_Cancellation",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_State",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "[State] = 'Draft'");
        }
    }
}
