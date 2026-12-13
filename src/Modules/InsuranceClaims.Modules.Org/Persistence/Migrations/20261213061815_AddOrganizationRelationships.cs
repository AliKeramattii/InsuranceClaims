using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddOrganizationRelationships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Org_OrganizationRelationship",
                schema: "dbo",
                columns: table => new
                {
                    OrganizationRelationshipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BrokerageOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BrokerageOrganizationType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    InsurerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InsurerOrganizationType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ProposalVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelationshipState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_OrganizationRelationship", x => x.OrganizationRelationshipId);
                    table.UniqueConstraint("AK_Org_OrganizationRelationship_OrganizationRelationshipId_ProposalVersionId_BrokerageOrganizationId_InsurerOrganizationId", x => new { x.OrganizationRelationshipId, x.ProposalVersionId, x.BrokerageOrganizationId, x.InsurerOrganizationId });
                    table.CheckConstraint("CK_Org_OrganizationRelationship_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Org_OrganizationRelationship_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.CheckConstraint("CK_Org_Relationship_EffectivePeriod", "([RelationshipState] <> 'Active' OR [EffectiveFrom] IS NOT NULL) AND ([EffectiveUntil] IS NULL OR ([EffectiveFrom] IS NOT NULL AND [EffectiveFrom] < [EffectiveUntil]))");
                    table.CheckConstraint("CK_Org_Relationship_OrganizationTypes", "[BrokerageOrganizationType] = 'Brokerage' AND [InsurerOrganizationType] = 'InsuranceCompany'");
                    table.CheckConstraint("CK_Org_Relationship_State", "[RelationshipState] IN ('Pending','Active','Suspended','Ended')");
                    table.ForeignKey(
                        name: "FK_Org_OrganizationRelationship_Org_Organization_BrokerageOrganizationId_BrokerageOrganizationType",
                        columns: x => new { x.BrokerageOrganizationId, x.BrokerageOrganizationType },
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumns: new[] { "OrganizationId", "OrganizationType" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_OrganizationRelationship_Org_Organization_InsurerOrganizationId_InsurerOrganizationType",
                        columns: x => new { x.InsurerOrganizationId, x.InsurerOrganizationType },
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumns: new[] { "OrganizationId", "OrganizationType" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_RelationshipApproval",
                schema: "dbo",
                columns: table => new
                {
                    RelationshipApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelationshipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProposalVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BrokerageOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InsurerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovalSide = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ApproverOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApproverMembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovalOutcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_RelationshipApproval", x => x.RelationshipApprovalId);
                    table.CheckConstraint("CK_Org_RelationshipApproval_DecidedAt_Utc", "DATEPART(tzoffset, [DecidedAt]) = 0");
                    table.CheckConstraint("CK_Org_RelationshipApproval_Outcome", "[ApprovalOutcome] IN ('Approved','Rejected')");
                    table.CheckConstraint("CK_Org_RelationshipApproval_Side", "([ApprovalSide] = 'Brokerage' AND [ApproverOrganizationId] = [BrokerageOrganizationId]) OR ([ApprovalSide] = 'Insurer' AND [ApproverOrganizationId] = [InsurerOrganizationId])");
                    table.ForeignKey(
                        name: "FK_Org_RelationshipApproval_Org_Membership_ApproverOrganizationId_ApproverMembershipId",
                        columns: x => new { x.ApproverOrganizationId, x.ApproverMembershipId },
                        principalSchema: "dbo",
                        principalTable: "Org_Membership",
                        principalColumns: new[] { "OrganizationId", "MembershipId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_RelationshipApproval_Org_OrganizationRelationship_RelationshipId_ProposalVersionId_BrokerageOrganizationId_InsurerOrgani~",
                        columns: x => new { x.RelationshipId, x.ProposalVersionId, x.BrokerageOrganizationId, x.InsurerOrganizationId },
                        principalSchema: "dbo",
                        principalTable: "Org_OrganizationRelationship",
                        principalColumns: new[] { "OrganizationRelationshipId", "ProposalVersionId", "BrokerageOrganizationId", "InsurerOrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Org_OrganizationRelationship_BrokerageOrganizationId_BrokerageOrganizationType",
                schema: "dbo",
                table: "Org_OrganizationRelationship",
                columns: new[] { "BrokerageOrganizationId", "BrokerageOrganizationType" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_OrganizationRelationship_BrokerageOrganizationId_InsurerOrganizationId",
                schema: "dbo",
                table: "Org_OrganizationRelationship",
                columns: new[] { "BrokerageOrganizationId", "InsurerOrganizationId" },
                unique: true,
                filter: "[RelationshipState] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Org_OrganizationRelationship_InsurerOrganizationId_InsurerOrganizationType",
                schema: "dbo",
                table: "Org_OrganizationRelationship",
                columns: new[] { "InsurerOrganizationId", "InsurerOrganizationType" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_RelationshipApproval_ApproverOrganizationId_ApproverMembershipId",
                schema: "dbo",
                table: "Org_RelationshipApproval",
                columns: new[] { "ApproverOrganizationId", "ApproverMembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_RelationshipApproval_RelationshipId_ProposalVersionId_ApprovalSide",
                schema: "dbo",
                table: "Org_RelationshipApproval",
                columns: new[] { "RelationshipId", "ProposalVersionId", "ApprovalSide" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Org_RelationshipApproval_RelationshipId_ProposalVersionId_BrokerageOrganizationId_InsurerOrganizationId",
                schema: "dbo",
                table: "Org_RelationshipApproval",
                columns: new[] { "RelationshipId", "ProposalVersionId", "BrokerageOrganizationId", "InsurerOrganizationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Org_RelationshipApproval",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_OrganizationRelationship",
                schema: "dbo");
        }
    }
}
