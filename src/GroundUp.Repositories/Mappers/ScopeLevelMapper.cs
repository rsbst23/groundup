using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Entities.Scopes;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Repositories.Mappers;

/// <summary>
/// Mapperly source-generated mapper for <see cref="ScopeLevel"/>.
/// </summary>
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class ScopeLevelMapper
{
    /// <summary>Maps a ScopeLevel entity to a ScopeLevelDto.</summary>
    public static partial ScopeLevelDto ToDto(ScopeLevel entity);
}
