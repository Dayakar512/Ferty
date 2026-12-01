namespace FertErp.Domain;

public class User : Entity
{
    [Len(100)] public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    [Len(500)] public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public int FailedCount { get; set; }
    public DateTime? LockoutUntilUtc { get; set; }
    [Len(64)] public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    [Len(500)] public string? TotpSecretProtected { get; set; }
    public bool TotpEnabled { get; set; }
    public long LastTotpStep { get; set; }
    public decimal MaxDiscountPercent { get; set; }
}
public class UserShop : Entity { public int UserId { get; set; } public int ShopId { get; set; } }

/// <summary>
/// A browser this user has marked as trusted. On a trusted browser the password is skipped and only the
/// authenticator code is asked for. Only the hash of the random token is stored, never the token itself.
/// Requires two-step sign-in to be on, and is cleared whenever the password or two-step secret changes.
/// </summary>
public class TrustedDevice : Entity
{
    public int UserId { get; set; }
    [Len(64)] public string TokenHash { get; set; } = "";
    [Len(200)] public string Label { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime LastUsedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
}
public class RolePermission : Entity
{
    public UserRole Role { get; set; }
    [Len(60)] public string Permission { get; set; } = "";
}
/// <summary>Append-only (FR-37). A database trigger rejects UPDATE and DELETE.</summary>
public class AuditLog : Entity
{
    public int? ShopId { get; set; }
    public int UserId { get; set; }
    [Len(100)] public string UserName { get; set; } = "";
    public DateTime AtUtc { get; set; }
    [Len(60)] public string Action { get; set; } = "";
    [Len(100)] public string EntityName { get; set; } = "";
    [Len(50)] public string EntityId { get; set; } = "";
    [Len(0)] public string? OldValues { get; set; }
    [Len(0)] public string? NewValues { get; set; }
}
/// <summary>One row per successful posting; the unique key makes a repeated submit return the first document.</summary>
public class PostedRequest : Entity
{
    [Len(80)] public string Key { get; set; } = "";
    public int ShopId { get; set; }
    public int UserId { get; set; }
    [Len(30)] public string DocumentType { get; set; } = "";
    public int DocumentId { get; set; }
    [Len(40)] public string DocumentNo { get; set; } = "";
    public DateTime AtUtc { get; set; }
}
public class ApprovalRequest : ShopEntity
{
    public ApprovalType Type { get; set; }
    public int? ReferenceId { get; set; }
    [Len(64)] public string? PayloadHash { get; set; }
    [Len(500)] public string Summary { get; set; } = "";
    [Len(500)] public string Reason { get; set; } = "";
    public WorkflowStatus Status { get; set; } = WorkflowStatus.Pending;
    public int RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    [Len(500)] public string? DecisionNote { get; set; }
}
