using Riok.Mapperly.Abstractions;

namespace GroundUp.Tests.Host.Documents;

[Mapper]
public static partial class DocumentMapper
{
    public static partial DocumentDto ToDto(Document entity);

    public static partial Document ToEntity(DocumentDto dto);
}
