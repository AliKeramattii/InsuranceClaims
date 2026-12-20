using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

public interface IPersonalAudience
{
    Task<Guid[]> ActiveAsync(Guid[] accounts, DbTransaction transaction, CancellationToken token);
}
