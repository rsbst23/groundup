using Riok.Mapperly.Abstractions;

namespace GroundUp.Tests.Host.TestItems;

[Mapper]
public static partial class TestItemMapper
{
    public static partial TestItemDto ToDto(TestItem entity);

    public static partial TestItem ToEntity(TestItemDto dto);
}