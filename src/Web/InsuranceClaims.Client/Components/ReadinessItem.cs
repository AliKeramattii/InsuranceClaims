namespace InsuranceClaims.Client.Components;

/// <summary>One thing a step needs: the field that holds it, its name, and whether it is there.</summary>
public sealed record ReadinessItem(string Field, string Label, bool Done);
