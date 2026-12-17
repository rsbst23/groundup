using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

[Mapper]
public static partial class ProjectMapper
{
    public static partial ProjectDto ToDto(Project entity);
    public static partial Project ToEntity(ProjectDto dto);
}
