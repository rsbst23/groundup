using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using Riok.Mapperly.Abstractions;

namespace ProjectTracker.Api.Mappers;

[Mapper]
public static partial class TodoItemMapper
{
    public static partial TodoItemDto ToDto(TodoItem entity);
    public static partial TodoItem ToEntity(TodoItemDto dto);
}
