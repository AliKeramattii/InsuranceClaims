using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddTenantDomains : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Org_TenantDomain",
                schema: "dbo",
                columns: table => new
                {
                    Hostname = table.Column<string>(type: "varchar(253)", unicode: false, maxLength: 253, nullable: false, collation: "Latin1_General_100_BIN2"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_TenantDomain", x => x.Hostname);
                    table.CheckConstraint("CK_Org_TenantDomain_Hostname", "DATALENGTH([Hostname]) = LEN([Hostname]) AND [Hostname] LIKE '%.%' AND [Hostname] NOT LIKE '%[^a-z0-9.-]%' AND [Hostname] NOT LIKE '[.-]%' AND [Hostname] NOT LIKE '%[.-]' AND [Hostname] NOT LIKE '%..%' AND [Hostname] NOT LIKE '%.-%' AND [Hostname] NOT LIKE '%-.%' AND [Hostname] NOT LIKE '%' + REPLICATE('[a-z0-9-]', 64) + '%'");
                    table.ForeignKey(
                        name: "FK_Org_TenantDomain_Org_BrokerageTenant_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Org_BrokerageTenant",
                        principalColumn: "TenantId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Org_TenantDomain_TenantId",
                schema: "dbo",
                table: "Org_TenantDomain",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Org_TenantDomain",
                schema: "dbo");
        }
    }
}
