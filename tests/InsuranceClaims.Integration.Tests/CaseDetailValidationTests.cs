using InsuranceClaims.Modules.Case.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The rules of the parties and insurance policy requests that need no stored data.</summary>
public sealed class CaseDetailValidationTests
{
    private static PartyRequest Party(
        string? name = null,
        string? mobile = null,
        string? side = null,
        string[]? roles = null,
        int? vehicle = null,
        Guid? id = null) => new(id, name, mobile, side, roles ?? ["Owner"], vehicle);

    private static PolicyRequest Policy(
        string? side = "InjuredParty", string? coverage = "ThirdParty", string? insurer = null, string? number = null) =>
        new(side, coverage, insurer, number, null, null);

    [Fact]
    public void NameAndMobile_AreOptional_AndTwoDriversOfTwoVehiclesAreAccepted()
    {
        PartiesRequest request = new(
        [
            Party(roles: ["Driver", "Owner"], vehicle: 1),
            Party("Synthetic person", "09120000000", "AtFaultParty", ["Driver", "Injured"], 2),
            Party(roles: ["Pedestrian", "Injured"]),
        ]);

        Assert.Empty(CaseEndpoints.ValidateParties(request));
        Assert.Empty(CaseEndpoints.ValidateParties(new PartiesRequest([])));
    }

    public static TheoryData<string> BrokenParties =>
    [
        "missing", "null-entry", "no-role", "unknown-role", "repeated-role", "blank-name", "long-name", "bad-mobile",
        "bad-side", "vehicle-zero", "vehicle-three", "same-id", "three-drivers", "two-drivers-one-vehicle", "too-many",
    ];

    [Theory]
    [MemberData(nameof(BrokenParties))]
    public void ABrokenPartyList_IsRefused_WithoutRepeatingWhatWasSent(string broken)
    {
        Guid id = Guid.NewGuid();
        PartyRequest?[]? parties = broken switch
        {
            "missing" => null,
            "null-entry" => [null],
            "no-role" => [Party(roles: [])],
            "unknown-role" => [Party(roles: ["synthetic-secret"])],
            "repeated-role" => [Party(roles: ["Owner", "Owner"])],
            "blank-name" => [Party(name: "   ")],
            "long-name" => [Party(name: new string('x', 201))],
            "bad-mobile" => [Party(mobile: "synthetic-secret")],
            "bad-side" => [Party(side: "synthetic-secret")],
            "vehicle-zero" => [Party(vehicle: 0)],
            "vehicle-three" => [Party(vehicle: 3)],
            "same-id" => [Party(id: id), Party(id: id)],
            "three-drivers" => [.. Enumerable.Range(0, 3).Select(_ => Party(roles: ["Driver"]))],
            "two-drivers-one-vehicle" => [Party(roles: ["Driver"], vehicle: 1), Party(roles: ["Driver"], vehicle: 1)],
            _ => [.. Enumerable.Range(0, 21).Select(_ => Party())],
        };

        Dictionary<string, string[]> errors = CaseEndpoints.ValidateParties(new PartiesRequest(parties));

        Assert.Equal("parties", Assert.Single(errors.Keys));
        Assert.DoesNotContain("synthetic-secret", errors["parties"][0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheFourSlots_AreAccepted()
    {
        PoliciesRequest request = new(
        [
            Policy(), Policy(coverage: "Body"), Policy("AtFaultParty"), Policy("AtFaultParty", "Body"),
        ]);

        Assert.Empty(CaseEndpoints.ValidatePolicies(request));
    }

    public static TheoryData<string> BrokenPolicies =>
        ["missing", "null-entry", "no-side", "bad-coverage", "same-slot", "blank-insurer", "long-number", "five"];

    [Theory]
    [MemberData(nameof(BrokenPolicies))]
    public void ABrokenPolicyList_IsRefused(string broken)
    {
        PolicyRequest?[]? policies = broken switch
        {
            "missing" => null,
            "null-entry" => [null],
            "no-side" => [Policy(side: null)],
            "bad-coverage" => [Policy(coverage: "Life")],
            "same-slot" => [Policy(), Policy()],
            "blank-insurer" => [Policy(insurer: " ")],
            "long-number" => [Policy(number: new string('1', 101))],
            _ => [.. Enumerable.Range(0, 5).Select(_ => Policy())],
        };

        Assert.Equal("policies", Assert.Single(CaseEndpoints.ValidatePolicies(new PoliciesRequest(policies)).Keys));
    }
}
