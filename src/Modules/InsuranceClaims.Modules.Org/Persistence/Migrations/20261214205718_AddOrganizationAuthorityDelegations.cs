using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddOrganizationAuthorityDelegations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Org_MembershipRoleGrant_OrganizationId_RoleGrantId",
                schema: "dbo",
                table: "Org_MembershipRoleGrant",
                columns: new[] { "OrganizationId", "RoleGrantId" });

            migrationBuilder.CreateTable(
                name: "Org_AuthorityDelegation",
                schema: "dbo",
                columns: table => new
                {
                    DelegationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GranteeRoleGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GranteeRoleVersion = table.Column<int>(type: "int", nullable: false),
                    PermissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceDelegationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IssuingPlatformGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MayDelegate = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_AuthorityDelegation", x => new { x.OrganizationId, x.DelegationId });
                    table.UniqueConstraint("AK_Org_AuthorityDelegation_OrganizationId_PermissionId_DelegationId", x => new { x.OrganizationId, x.PermissionId, x.DelegationId });
                    table.CheckConstraint("CK_Org_AuthorityDelegation_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Org_AuthorityDelegation_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.CheckConstraint("CK_Org_AuthorityDelegation_Interval", "[EffectiveUntil] > [EffectiveFrom]");
                    table.CheckConstraint("CK_Org_AuthorityDelegation_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Org_AuthorityDelegation_Source", "([SourceDelegationId] IS NULL AND [IssuingPlatformGrantId] IS NOT NULL)\nOR ([SourceDelegationId] IS NOT NULL AND [SourceDelegationId] <> [DelegationId]\n    AND [IssuingPlatformGrantId] IS NULL AND [MayDelegate] = 0)");
                    table.ForeignKey(
                        name: "FK_Org_AuthorityDelegation_Org_AuthorityDelegation_OrganizationId_PermissionId_SourceDelegationId",
                        columns: x => new { x.OrganizationId, x.PermissionId, x.SourceDelegationId },
                        principalSchema: "dbo",
                        principalTable: "Org_AuthorityDelegation",
                        principalColumns: new[] { "OrganizationId", "PermissionId", "DelegationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_AuthorityDelegation_Org_MembershipRoleGrant_OrganizationId_GranteeRoleGrantId",
                        columns: x => new { x.OrganizationId, x.GranteeRoleGrantId },
                        principalSchema: "dbo",
                        principalTable: "Org_MembershipRoleGrant",
                        principalColumns: new[] { "OrganizationId", "RoleGrantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_AuthorityDelegation_Org_Permission_OrganizationId_PermissionId",
                        columns: x => new { x.OrganizationId, x.PermissionId },
                        principalSchema: "dbo",
                        principalTable: "Org_Permission",
                        principalColumns: new[] { "OrganizationId", "PermissionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Org_AuthorityDelegation_OrganizationId_GranteeRoleGrantId_PermissionId_MayDelegate",
                schema: "dbo",
                table: "Org_AuthorityDelegation",
                columns: new[] { "OrganizationId", "GranteeRoleGrantId", "PermissionId", "MayDelegate" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_AuthorityDelegation_OrganizationId_PermissionId_SourceDelegationId",
                schema: "dbo",
                table: "Org_AuthorityDelegation",
                columns: new[] { "OrganizationId", "PermissionId", "SourceDelegationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Org_AuthorityDelegation",
                schema: "dbo");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Org_MembershipRoleGrant_OrganizationId_RoleGrantId",
                schema: "dbo",
                table: "Org_MembershipRoleGrant");
        }
    }
}
