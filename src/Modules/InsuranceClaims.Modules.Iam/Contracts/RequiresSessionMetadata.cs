namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Marks an endpoint that itself refuses every anonymous request with 401. The CSRF check lets such
/// a request through to that refusal; every other state-changing request must carry a valid token.
/// Never put it on an endpoint that does anything for an anonymous caller.
/// </summary>
public sealed class RequiresSessionMetadata;
