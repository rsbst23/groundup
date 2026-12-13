using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

[Mapper]
public static partial class CustomerMapper
{
    public static partial CustomerDto ToDto(Customer entity);
    public static partial Customer ToEntity(CustomerDto dto);
}
