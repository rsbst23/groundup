using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

/// <summary>
/// Star mapping (GU-122) for the repository's base class. The project's key and name are not in the star: the list joins
/// them (<c>ProjectStarRepository.ListAsync</c>); the server sets the person and the time on a write.
/// </summary>
[Mapper]
public static partial class ProjectStarMapper
{
    [MapperIgnoreSource(nameof(ProjectStar.Id))]
    [MapperIgnoreSource(nameof(ProjectStar.TenantId))]
    [MapperIgnoreSource(nameof(ProjectStar.UserId))]
    [MapperIgnoreTarget(nameof(StarredProjectDto.Key))]
    [MapperIgnoreTarget(nameof(StarredProjectDto.Name))]
    public static partial StarredProjectDto ToDto(ProjectStar entity);

    [MapperIgnoreTarget(nameof(ProjectStar.Id))]
    [MapperIgnoreTarget(nameof(ProjectStar.TenantId))]
    [MapperIgnoreTarget(nameof(ProjectStar.UserId))]
    [MapperIgnoreSource(nameof(StarredProjectDto.Key))]
    [MapperIgnoreSource(nameof(StarredProjectDto.Name))]
    public static partial ProjectStar ToEntity(StarredProjectDto dto);
}
