using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddRepresentationTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_Representation",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApplicantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.ForeignKey(name: "FK_Case_Representation_OwnerTenantId", column: x => x.OwnerTenantId,
                        principalSchema: "dbo", principalTable: "Org_BrokerageTenant", principalColumn: "TenantId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Case_Representation_ApplicantId", column: x => x.ApplicantId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Case_Representation_ReviewerId", column: x => x.ReviewerId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Case_Representation_RevokedBy", column: x => x.RevokedBy,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.PrimaryKey("PK_Case_Representation", x => new { x.OwnerTenantId, x.RequestId });
                    table.CheckConstraint("CK_Case_Representation_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Case_Representation_ExpiresAt_Utc", "DATEPART(tzoffset, [ExpiresAt]) = 0");
                    table.CheckConstraint("CK_Case_Representation_RequestedAt_Utc", "DATEPART(tzoffset, [RequestedAt]) = 0");
                    table.CheckConstraint("CK_Case_Representation_Review", "([ReviewerId] IS NULL AND [ReviewedAt] IS NULL AND [DecisionId] IS NULL AND [CaseId] IS NULL\n AND [PartyId] IS NULL AND [EffectiveFrom] IS NULL)\nOR ([ReviewerId] IS NOT NULL AND [ReviewerId] <> [ApplicantId] AND [ReviewedAt] IS NOT NULL\n AND [ReviewedAt] >= [RequestedAt] AND [DecisionId] IS NOT NULL AND [CaseId] IS NOT NULL AND [PartyId] IS NOT NULL)");
                    table.CheckConstraint("CK_Case_Representation_ReviewedAt_Utc", "DATEPART(tzoffset, [ReviewedAt]) = 0");
                    table.CheckConstraint("CK_Case_Representation_Revocation", "([RevokedAt] IS NULL AND [RevokedBy] IS NULL AND [RevocationId] IS NULL)\nOR ([RevokedAt] IS NOT NULL AND [RevokedBy] IS NOT NULL AND [RevocationId] IS NOT NULL\n AND [EffectiveFrom] IS NOT NULL AND [RevokedAt] >= [ReviewedAt])");
                    table.CheckConstraint("CK_Case_Representation_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Case_Representation_Window", "([EffectiveFrom] IS NULL AND [ExpiresAt] IS NULL)\nOR ([EffectiveFrom] IS NOT NULL AND [ExpiresAt] IS NOT NULL AND [EffectiveFrom] < [ExpiresAt])");
                    table.ForeignKey(
                        name: "FK_Case_Representation_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Representation_OwnerTenantId_ApplicantId_EvidenceId_EvidenceVersionId",
                schema: "dbo",
                table: "Case_Representation",
                columns: new[] { "OwnerTenantId", "ApplicantId", "EvidenceId", "EvidenceVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Case_Representation_OwnerTenantId_CaseId",
                schema: "dbo",
                table: "Case_Representation",
                columns: new[] { "OwnerTenantId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Representation_OwnerTenantId_DecisionId",
                schema: "dbo",
                table: "Case_Representation",
                columns: new[] { "OwnerTenantId", "DecisionId" },
                unique: true,
                filter: "[DecisionId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_Representation",
                schema: "dbo");
        }
    }
}
