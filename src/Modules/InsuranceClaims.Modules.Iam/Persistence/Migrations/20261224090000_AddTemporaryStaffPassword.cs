using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddTemporaryStaffPassword : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TemporaryPasswordExpiresAt",
                schema: "dbo",
                table: "Iam_StaffCredential",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_StaffCredential_TemporaryPasswordExpiresAt_Utc",
                schema: "dbo",
                table: "Iam_StaffCredential",
                sql: "DATEPART(tzoffset, [TemporaryPasswordExpiresAt]) = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Without the column a temporary password would become an ordinary one.
            migrationBuilder.Sql(
                "UPDATE dbo.Iam_StaffCredential SET CredentialState = 'Suspended' "
                + "WHERE TemporaryPasswordExpiresAt IS NOT NULL AND CredentialState = 'Active';");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_StaffCredential_TemporaryPasswordExpiresAt_Utc",
                schema: "dbo",
                table: "Iam_StaffCredential");

            migrationBuilder.DropColumn(
                name: "TemporaryPasswordExpiresAt",
                schema: "dbo",
                table: "Iam_StaffCredential");
        }
    }
}
