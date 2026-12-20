using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Cfg.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCatalogHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Cfg_CatalogRevision",
                schema: "dbo",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Catalog = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    Publication = table.Column<int>(type: "int", nullable: false),
                    Codes = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.ForeignKey(name: "FK_Cfg_CatalogRevision_Iam_Account", column: x => x.ActorAccountId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.PrimaryKey("PK_Cfg_CatalogRevision", x => new { x.ScopeId, x.Catalog, x.Revision });
                    table.CheckConstraint("CK_Cfg_CatalogRevision_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Cfg_CatalogRevision_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Cfg_CatalogRevision_Version", "[Revision] > 0 AND [Publication] > 0 AND [EffectiveFrom] >= [RecordedAt]");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Cfg_CatalogRevision",
                schema: "dbo");
        }
    }
}
