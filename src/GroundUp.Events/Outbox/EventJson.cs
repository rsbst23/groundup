using System.Text.Json;

namespace GroundUp.Events.Outbox;

/// <summary>How events are written as JSON in the outbox (GU-125): the web defaults, camelCase, as the API.</summary>
public static class EventJson
{
    /// <summary>The serializer options.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}