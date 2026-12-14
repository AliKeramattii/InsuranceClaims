using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations;

internal partial class PersonalOtpChallenges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "PersonalPhoneKey",
            schema: "dbo",
            table: "Iam_AuthenticationChallenge",
            type: "binary(32)",
            fixedLength: true,
            maxLength: 32,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Iam_AuthenticationChallenge_PersonalPhoneKey_ChallengeGeneration",
            schema: "dbo",
            table: "Iam_AuthenticationChallenge",
            columns: ["PersonalPhoneKey", "ChallengeGeneration"],
            unique: true,
            filter: "[PersonalPhoneKey] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Iam_AuthenticationChallenge_PersonalPhoneKey_ChallengeGeneration",
            schema: "dbo",
            table: "Iam_AuthenticationChallenge");

        migrationBuilder.DropColumn(
            name: "PersonalPhoneKey",
            schema: "dbo",
            table: "Iam_AuthenticationChallenge");
    }
}
