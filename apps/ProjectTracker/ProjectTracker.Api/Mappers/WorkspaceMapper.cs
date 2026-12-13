using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

[Mapper]
public static partial class WorkspaceMapper
{
    public static partial WorkspaceDto ToDto(Workspace entity);
    public static partial Workspace ToEntity(WorkspaceDto dto);
}
