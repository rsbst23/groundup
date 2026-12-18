using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Auth.Repositories.Mappers;

/// <summary>
/// Mapperly source-generated mapper for ClientKey ↔ StoredClientKeyDto conversions (GU-143).
/// </summary>
[Mapper]
public static partial class ClientKeyMapper
{
    /// <summary>Maps a ClientKey entity to a StoredClientKeyDto.</summary>
    [MapperIgnoreSource(nameof(ClientKey.CreatedBy))]
    [MapperIgnoreSource(nameof(ClientKey.UpdatedAt))]
    [MapperIgnoreSource(nameof(ClientKey.UpdatedBy))]
    public static partial StoredClientKeyDto ToDto(ClientKey entity);

    /// <summary>Maps a StoredClientKeyDto to a ClientKey entity; the audit fields are set on save.</summary>
    [MapperIgnoreTarget(nameof(ClientKey.CreatedBy))]
    [MapperIgnoreTarget(nameof(ClientKey.UpdatedAt))]
    [MapperIgnoreTarget(nameof(ClientKey.UpdatedBy))]
    public static partial ClientKey ToEntity(StoredClientKeyDto dto);
}
