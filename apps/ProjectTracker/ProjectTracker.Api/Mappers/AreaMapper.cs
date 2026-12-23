using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

/// <summary>Area mapping (GU-40). The service sets the order before a write; the caller's rights are added on reads.</summary>
[Mapper]
public static partial class AreaMapper
{
    [MapperIgnoreSource(nameof(Area.TenantId))]
    [MapperIgnoreTarget(nameof(AreaDto.MayAddIssues))]
    public static partial AreaDto ToDto(Area entity);

    [MapperIgnoreTarget(nameof(Area.TenantId))]
    [MapperIgnoreSource(nameof(AreaDto.MayAddIssues))]
    public static partial Area ToEntity(AreaDto dto);
}
