using GroundUp.Sample.Dtos;
using GroundUp.Sample.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Sample.Mappers;

[Mapper]
public static partial class WorkspaceMapper
{
    public static partial WorkspaceDto ToDto(Workspace entity);
    public static partial Workspace ToEntity(WorkspaceDto dto);
}
