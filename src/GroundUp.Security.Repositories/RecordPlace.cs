namespace GroundUp.Security.Repositories;

/// <summary>Where a secured record sits: its scope and its access key.</summary>
/// <param name="Scope">The record's scope.</param>
/// <param name="Key">Its access key: its container's id, its own id, or null.</param>
internal sealed record RecordPlace(Guid Scope, Guid? Key);
