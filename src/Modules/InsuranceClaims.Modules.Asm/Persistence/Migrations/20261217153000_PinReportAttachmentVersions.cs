using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations;

internal partial class PinReportAttachmentVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<Guid>(
            name: "DocumentVersionId", schema: "dbo", table: "Asm_ReportAttachment",
            type: "uniqueidentifier", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "DocumentVersionId", schema: "dbo", table: "Asm_ReportAttachment");
}
