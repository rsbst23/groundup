using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// The projects of the current organization (GU-113), with the questions about keys that need the old keys
/// too: a key is taken when any project of the organization has it or had it.
/// </summary>
public interface IProjectRepository : IBaseRepository<ProjectDto>
{
    /// <summary>Whether a project other than <paramref name="exceptProjectId"/> has or had <paramref name="key"/>.</summary>
    Task<bool> KeyTakenAsync(string key, Guid? exceptProjectId, CancellationToken cancellationToken = default);

    /// <summary>The keys (current and old) of the organization's projects that start with <paramref name="prefix"/>, for finding a free one.</summary>
    Task<IReadOnlyList<string>> KeysStartingWithAsync(string prefix, CancellationToken cancellationToken = default);
}
