using System.Net;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Claims;

public enum EvidenceUse { None, Optional, Required }

public sealed record FinancialCommand(string Title, string Path, string? Version,
    Func<FinancialInput, object> BuildInput, EvidenceUse Evidence = EvidenceUse.None,
    bool Reason = true, bool Amount = false, bool Idempotent = false, FreshAction? Fresh = null,
    HttpStatusCode ExpectedStatus = HttpStatusCode.OK);

public sealed record FinancialInput(string Reason, string AmountRials, DateOnly PaymentDate,
    Guid? EvidenceDocumentId, Guid? EvidenceVersionId);
