using System.Resources;
using InsuranceClaims.Client.Components;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Members;

internal static class MemberText
{
    private static readonly ResourceManager Text = new(typeof(MemberText));

    internal static IReadOnlyList<string> AssignableRoles { get; } = ["Broker", "Operator", "Assessor"];
    internal static IReadOnlyList<string> InsurerRoles { get; } = ["InsuranceClaimsOperator"];

    internal static string Get(string name) => Text.GetString(name) ?? name;

    internal static string State(string value) => Text.GetString("State_" + value) ?? UiText.ValueUnset;

    internal static StatusLook Look(string value) => value switch
    {
        "Active" => new(State(value), "success", IconName.Check),
        "Suspended" => new(State(value), "danger", IconName.Lock),
        _ => new(State(value), "neutral", IconName.Close),
    };

    internal static string Role(string value) => value switch
    {
        "InsuranceClaimsOperator" => "کارشناس خسارت بیمه‌گر",
        "InsuranceCompanyAdmin" => "مدیر شرکت بیمه",
        _ => Text.GetString("Role_" + value) ?? UiText.ValueUnset,
    };

    internal static string Roles(IReadOnlyList<string> values) =>
        values.Count == 0 ? Get("NoRoles") : string.Join("، ", values.Select(Role));

    internal static string Error(string code) => Text.GetString("Error_" + code) ?? UiText.ForProblem(code);
}
