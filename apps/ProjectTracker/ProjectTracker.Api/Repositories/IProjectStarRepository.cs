using GroundUp.Core.Results;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// The stars of the current organization (GU-122). Every method is about one person's stars; the service passes the
/// caller, so no one reads or changes another person's. Who may star a project is the service's to decide.
/// </summary>
public interface IProjectStarRepository
{
    /// <summary>The person's starred projects with their current key and name, oldest star first.</summary>
    Task<OperationResult<IReadOnlyList<StarredProjectDto>>> ListAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The person's star on the project, or null when there is none.</summary>
    Task<OperationResult<StarredProjectDto?>> FindAsync(Guid userId, Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>How many stars the person has in the organization.</summary>
    Task<OperationResult<int>> CountAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stars the project for the person at <paramref name="starredAt"/>. When a star is already there (also one added
    /// at the same moment by another request) that star is returned and nothing changes.
    /// </summary>
    Task<OperationResult<StarredProjectDto>> AddAsync(Guid userId, Guid projectId, DateTime starredAt, CancellationToken cancellationToken = default);

    /// <summary>Removes the person's star on the project; no star is not an error.</summary>
    Task<OperationResult> RemoveAsync(Guid userId, Guid projectId, CancellationToken cancellationToken = default);
}
