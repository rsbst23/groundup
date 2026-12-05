using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Auth.Repositories.Mappers;

/// <summary>
/// Mapperly mapper for <see cref="UserRole"/> and <see cref="UserRoleDto"/>. Until the DTOs move to
/// scopes (GU-105 task 6), <see cref="UserRoleDto.TenantId"/> carries the assignment's scope.
/// </summary>
[Mapper]
public static partial class AuthUserRoleMapper
{
    /// <summary>Maps an assignment to its DTO (without the role name).</summary>
    [MapProperty(nameof(UserRole.ScopeId), nameof(UserRoleDto.TenantId))]
    [MapperIgnoreSource(nameof(UserRole.LevelId))]
    [MapperIgnoreSource(nameof(UserRole.Role))]
    [MapperIgnoreSource(nameof(UserRole.User))]
    [MapperIgnoreSource(nameof(UserRole.CreatedAt))]
    [MapperIgnoreSource(nameof(UserRole.CreatedBy))]
    [MapperIgnoreSource(nameof(UserRole.UpdatedAt))]
    [MapperIgnoreSource(nameof(UserRole.UpdatedBy))]
    [MapperIgnoreTarget(nameof(UserRoleDto.RoleName))]
    public static partial UserRoleDto ToDto(UserRole entity);

    /// <summary>Maps a DTO to an assignment; the repository sets the level.</summary>
    [MapProperty(nameof(UserRoleDto.TenantId), nameof(UserRole.ScopeId))]
    [MapperIgnoreSource(nameof(UserRoleDto.RoleName))]
    [MapperIgnoreTarget(nameof(UserRole.LevelId))]
    [MapperIgnoreTarget(nameof(UserRole.Role))]
    [MapperIgnoreTarget(nameof(UserRole.User))]
    [MapperIgnoreTarget(nameof(UserRole.CreatedAt))]
    [MapperIgnoreTarget(nameof(UserRole.CreatedBy))]
    [MapperIgnoreTarget(nameof(UserRole.UpdatedAt))]
    [MapperIgnoreTarget(nameof(UserRole.UpdatedBy))]
    public static partial UserRole ToEntity(UserRoleDto dto);
}
