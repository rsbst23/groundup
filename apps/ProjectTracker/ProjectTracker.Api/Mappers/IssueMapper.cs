using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

/// <summary>
/// Issue mapping for writes (GU-92). Reads use <c>IssueRepository</c>'s projection, which adds the key from
/// the project's current key. The service fills type, status, priority and the reporter's name before a write.
/// </summary>
[Mapper]
public static partial class IssueMapper
{
    [MapperIgnoreSource(nameof(Issue.Project))]
    [MapperIgnoreSource(nameof(Issue.Area))]
    public static partial IssueDto ToDto(Issue entity);

    [MapperIgnoreTarget(nameof(Issue.Project))]
    [MapperIgnoreTarget(nameof(Issue.Area))]
    [MapperIgnoreSource(nameof(IssueDto.Key))]
    [MapperIgnoreSource(nameof(IssueDto.ProjectName))]
    [MapperIgnoreSource(nameof(IssueDto.AreaName))]
    public static partial Issue ToEntity(IssueDto dto);
}
