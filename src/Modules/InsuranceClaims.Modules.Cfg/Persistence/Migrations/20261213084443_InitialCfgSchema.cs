using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Cfg.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialCfgSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Cfg_BrandProfile",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DraftPrimaryColor = table.Column<string>(type: "varchar(7)", unicode: false, maxLength: 7, nullable: true),
                    DraftAccentColor = table.Column<string>(type: "varchar(7)", unicode: false, maxLength: 7, nullable: true),
                    Previewed = table.Column<bool>(type: "bit", nullable: false),
                    PublishedVersion = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cfg_BrandProfile", x => x.OwnerTenantId);
                    table.CheckConstraint("CK_Cfg_BrandProfile_Draft", "([DraftPrimaryColor] IS NULL AND [DraftAccentColor] IS NULL AND [Previewed] = 0)\nOR ([DraftPrimaryColor] IS NOT NULL AND [DraftAccentColor] IS NOT NULL)");
                    table.CheckConstraint("CK_Cfg_BrandProfile_PublishedVersion", "[PublishedVersion] >= 0");
                });

            migrationBuilder.CreateTable(
                name: "Cfg_BrandPublication",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    PrimaryColor = table.Column<string>(type: "varchar(7)", unicode: false, maxLength: 7, nullable: false),
                    AccentColor = table.Column<string>(type: "varchar(7)", unicode: false, maxLength: 7, nullable: false),
                    Action = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RestoredVersion = table.Column<int>(type: "int", nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cfg_BrandPublication", x => new { x.OwnerTenantId, x.Version });
                    table.CheckConstraint("CK_Cfg_BrandPublication_Action", "([Action] IN ('Publish','Reset') AND [RestoredVersion] IS NULL)\nOR ([Action] = 'Rollback' AND [RestoredVersion] IS NOT NULL\n    AND [RestoredVersion] > 0 AND [RestoredVersion] < [Version])");
                    table.CheckConstraint("CK_Cfg_BrandPublication_PublishedAt_Utc", "DATEPART(tzoffset, [PublishedAt]) = 0");
                    table.CheckConstraint("CK_Cfg_BrandPublication_Version", "[Version] > 0");
                    table.ForeignKey(
                        name: "FK_Cfg_BrandPublication_Cfg_BrandProfile_OwnerTenantId",
                        column: x => x.OwnerTenantId,
                        principalSchema: "dbo",
                        principalTable: "Cfg_BrandProfile",
                        principalColumn: "OwnerTenantId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cfg_BrandProfile_OrganizationId",
                schema: "dbo",
                table: "Cfg_BrandProfile",
                column: "OrganizationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Cfg_BrandPublication",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Cfg_BrandProfile",
                schema: "dbo");
        }
    }
}
