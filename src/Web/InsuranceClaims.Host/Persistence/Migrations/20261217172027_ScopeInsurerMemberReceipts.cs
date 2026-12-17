using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Host.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class ScopeInsurerMemberReceipts : Migration
    {
        private const string ScopedKey = "UX_Ops_TechnicalReceipt_ScopedKey";
        private const string Receipts = "Ops_TechnicalReceipt";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(ScopedKey, Receipts, "dbo");
            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerTenantId",
                schema: "dbo",
                table: "Ops_TechnicalReceipt",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");
            CreateScopedKey(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Ops_TechnicalReceipt WHERE OwnerTenantId IS NULL)
                    THROW 51000, 'Organization receipt history prevents rollback.', 1;
                """);

            migrationBuilder.DropIndex(ScopedKey, Receipts, "dbo");
            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerTenantId",
                schema: "dbo",
                table: "Ops_TechnicalReceipt",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
            CreateScopedKey(migrationBuilder);
        }

        private static void CreateScopedKey(MigrationBuilder migrationBuilder) =>
            migrationBuilder.CreateIndex(ScopedKey, Receipts,
                new[] { "OwnerTenantId", "ActorAccountId", "ActingOrganizationId", "OperationCode", "ContractVersion",
                    "ResourceScope", "IdempotencyKey" }, schema: "dbo", unique: true);
    }
}
