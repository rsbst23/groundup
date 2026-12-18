using System.Diagnostics;

namespace GroundUp.Core.Diagnostics;

/// <summary>
/// GroundUp's names for logs and traces (GU-123), in one place: the activity sources an exporter subscribes to, the tags
/// GroundUp puts on spans, and the properties it adds to log lines.
/// </summary>
public static class GroundUpTelemetry
{
    /// <summary>The source of the event bus's spans: one per publish, one per handler.</summary>
    public const string EventsSourceName = "GroundUp.Events";

    /// <summary>The source of background runs' spans (a cleanup sweep, the seeding, the startup migration).</summary>
    public const string BackgroundSourceName = "GroundUp.Background";

    /// <summary>The event bus's activity source.</summary>
    public static readonly ActivitySource Events = new(EventsSourceName);

    /// <summary>The background runs' activity source.</summary>
    public static readonly ActivitySource Background = new(BackgroundSourceName);

    /// <summary>
    /// A type's name as people write it, for span names and tags: <c>EntityCreatedEvent&lt;IssueDto&gt;</c> rather than
    /// <c>EntityCreatedEvent`1</c>. Nested generic arguments are written the same way; namespaces are left out.
    /// </summary>
    public static string DisplayName(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!type.IsGenericType)
            return type.Name;
        var name = type.Name;
        var tick = name.IndexOf('`');
        var bare = tick < 0 ? name : name[..tick];
        return $"{bare}<{string.Join(", ", type.GetGenericArguments().Select(DisplayName))}>";
    }

    /// <summary>Tags on spans.</summary>
    public static class Tags
    {
        public const string CorrelationId = "groundup.correlation_id";
        public const string TenantId = "groundup.tenant_id";
        public const string UserId = "groundup.user_id";
        public const string ScopeKey = "groundup.scope_key";
        public const string EventType = "groundup.event_type";
        public const string EventId = "groundup.event_id";
        public const string HandlerType = "groundup.handler_type";
        public const string ErrorType = "error.type";
    }

    /// <summary>Properties on log lines (the names of the log scopes' values).</summary>
    public static class Properties
    {
        public const string CorrelationId = "CorrelationId";
        public const string TenantId = "TenantId";
        public const string UserId = "UserId";
        public const string ScopeKey = "ScopeKey";
        public const string BackgroundRun = "BackgroundRun";
    }
}
