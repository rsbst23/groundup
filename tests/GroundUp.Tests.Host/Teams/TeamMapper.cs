using Riok.Mapperly.Abstractions;

namespace GroundUp.Tests.Host.Teams;

[Mapper]
public static partial class TeamMapper
{
    public static partial TeamDto ToDto(Team entity);
    public static partial Team ToEntity(TeamDto dto);
}
