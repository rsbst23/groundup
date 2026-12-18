namespace GroundUp.Core.Diagnostics;

/// <summary>
/// Who and where the current request runs (GU-123), as the auth module resolved it: the values its log scope and span
/// carry. Scoped to the request. Code that writes about a request after that scope has closed (the one request log line
/// at the end) reads them here. Unset values are null; without the auth module all of them stay null.
/// </summary>
public sealed class RequestLogContext
{
    /// <summary>The signed-in user, if any.</summary>
    public Guid? UserId { get; set; }

    /// <summary>The organization the request runs in, if any.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>The scope the request runs in, <c>{levelKey}:{scopeId}</c>, if any.</summary>
    public string? ScopeKey { get; set; }
}
