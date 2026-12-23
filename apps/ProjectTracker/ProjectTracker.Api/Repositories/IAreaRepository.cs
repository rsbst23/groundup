using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// The areas of the current organization's projects (GU-40). Saving an area also keeps its grants' effective rows in
/// step (the security module's save interceptor): a new area takes its parent's, a moved one is recomputed with
/// everything inside it, a deleted one's grants are removed.
/// </summary>
public interface IAreaRepository : IBaseRepository<AreaDto>
{
    /// <summary>The project's areas, parents before their children, each level in its order.</summary>
    Task<OperationResult<IReadOnlyList<AreaDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>The area when it is one of the project's, else null.</summary>
    Task<AreaDto?> FindAsync(Guid projectId, Guid areaId, CancellationToken cancellationToken = default);

    /// <summary>The parent chain of <paramref name="areaId"/>, from it up to the top of its project.</summary>
    Task<IReadOnlyList<Guid>> ChainAsync(Guid projectId, Guid areaId, CancellationToken cancellationToken = default);

    /// <summary>Whether another area with the same parent has this name (compared without case).</summary>
    Task<bool> NameTakenAsync(Guid projectId, Guid? parentId, string name, Guid? exceptId, CancellationToken cancellationToken = default);

    /// <summary>The order after the last area with this parent.</summary>
    Task<int> NextOrderAsync(Guid projectId, Guid? parentId, CancellationToken cancellationToken = default);

    /// <summary>Whether the area has areas inside it.</summary>
    Task<bool> HasChildrenAsync(Guid areaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether issues are in the area, whoever may see them (a delete must not take issues the caller cannot see out of
    /// their area). Deleted issues do not count.
    /// </summary>
    Task<bool> HasIssuesAsync(Guid areaId, CancellationToken cancellationToken = default);
}
