using System;

namespace Entities.Entities.Security;

public class UsedInstallationProof
{
    public Guid Id { get; set; }
    public DateTime ExpiresUtc { get; set; }
}
