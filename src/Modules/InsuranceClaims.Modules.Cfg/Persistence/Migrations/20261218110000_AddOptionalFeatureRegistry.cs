using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Cfg.Persistence.Migrations;

internal partial class AddOptionalFeatureRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Cfg_FeatureRevision",
            schema: "dbo",
            columns: table => new
            {
                ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Feature = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                Revision = table.Column<int>(type: "int", nullable: false),
                Enabled = table.Column<bool>(type: "bit", nullable: true),
                PreviousValue = table.Column<bool>(type: "bit", nullable: true),
                RegistryVersion = table.Column<int>(type: "int", nullable: false),
                ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DecisionReference = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Reason = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                EffectiveAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Cfg_FeatureRevision", x => new { x.ScopeId, x.Feature, x.Revision });
                table.CheckConstraint("CK_Cfg_FeatureRevision_EffectiveAt_Utc", "DATEPART(tzoffset, [EffectiveAt]) = 0");
                table.CheckConstraint("CK_Cfg_FeatureRevision_Revision", "[Revision] > 0 AND [RegistryVersion] > 0");
                table.CheckConstraint("CK_Cfg_FeatureRevision_Scope", "[Enabled] IS NOT NULL OR [ScopeId] <> '00000000-0000-0000-0000-000000000000'");
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "Cfg_FeatureRevision", schema: "dbo");
}
