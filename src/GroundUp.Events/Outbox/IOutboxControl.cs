namespace GroundUp.Events.Outbox;

/// <summary>Pauses and resumes the outbox worker in this process (GU-125); a sample's Dev tools use it for the demo.</summary>
public interface IOutboxControl
{
    /// <summary>While true the worker takes no delivery: events are still stored and wait.</summary>
    bool Paused { get; set; }
}