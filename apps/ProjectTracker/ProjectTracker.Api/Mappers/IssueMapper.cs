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
    public static partial IssueDto ToDto(Issue entity);

    [MapperIgnoreTarget(nameof(Issue.Project))]
    [MapperIgnoreSource(nameof(IssueDto.Key))]
    [MapperIgnoreSource(nameof(IssueDto.ProjectName))]
    public static partial Issue ToEntity(IssueDto dto);
}
