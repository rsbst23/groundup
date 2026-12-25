using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// The issues of the current organization (GU-92). Every DTO it returns carries the key with the project's
/// current key. <see cref="IBaseRepository{TDto}.AddAsync"/> gives the issue the project's next number.
/// </summary>
public interface IIssueRepository : IBaseRepository<IssueDto>
{
    /// <summary>
    /// A page of one project's issues. A search term of the form <c>WEB-12</c> or <c>12</c> finds issue 12; any
    /// other term searches the title.
    /// </summary>
    Task<OperationResult<PaginatedData<IssueDto>>> ListAsync(Guid projectId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>The projects of the current organization that hold issues assigned to any of <paramref name="people"/> (GU-92D).</summary>
    Task<OperationResult<IReadOnlyList<Guid>>> ProjectsWithIssuesOfAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken = default);

    /// <summary>
    /// The projects of the current organization that hold an issue <paramref name="searchTerm"/> finds (GU-169), read as
    /// <see cref="ListAcrossAsync"/> reads it: <c>WEB-12</c> (the project's current key), <c>12</c>, or a title search.
    /// Not filtered by what the caller may read: the service checks each project.
    /// </summary>
    Task<OperationResult<IReadOnlyList<Guid>>> ProjectsMatchingAsync(string searchTerm, CancellationToken cancellationToken = default);

    /// <summary>
    /// A page of the issues of <paramref name="projects"/> (GU-92D), newest update first unless sorted. A search term
    /// `WEB-12` finds that project's issue 12 by its current key (an old key is not matched here; the issue's page
    /// still opens by it), `12` issue 12 of any of them; other text searches the title.
    /// </summary>
    Task<OperationResult<PaginatedData<IssueDto>>> ListAcrossAsync(IReadOnlyCollection<Guid> projects, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>The issue with <paramref name="number"/> in the project that has or had <paramref name="projectKey"/> (upper case); 404 when there is none.</summary>
    Task<OperationResult<IssueDto>> FindByKeyAsync(string projectKey, int number, CancellationToken cancellationToken = default);

    /// <summary>The areas among <paramref name="areaIds"/> where the caller may <paramref name="permissionKey"/> issues of the project (GU-40).</summary>
    Task<OperationResult<IReadOnlyList<Guid>>> AreasAllowedAsync(string permissionKey, Guid projectId, IReadOnlyCollection<Guid> areaIds, CancellationToken cancellationToken = default);

    /// <summary>The people among <paramref name="people"/> who may read the project's issues in <paramref name="areaId"/> (none: without an area), GU-40 gap Q3.</summary>
    Task<OperationResult<IReadOnlyList<Guid>>> PeopleWhoMayReadAsync(Guid projectId, Guid? areaId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken = default);
}
