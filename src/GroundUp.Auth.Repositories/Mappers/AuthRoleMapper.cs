using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Auth.Repositories.Mappers;

/// <summary>
/// Mapperly mapper for <see cref="Role"/> and <see cref="RoleDto"/>. Until the DTOs move to scopes
/// (GU-105 task 6), <see cref="RoleDto.TenantId"/> carries the owner scope and
/// <see cref="RoleDto.IsSystem"/> the built-in flag; the repository sets the tenant of a built-in
/// level Admin, which is owned at System.
/// </summary>
[Mapper]
public static partial class AuthRoleMapper
{
    /// <summary>Maps a role to its DTO.</summary>
    [MapProperty(nameof(Role.OwnerScopeId), nameof(RoleDto.TenantId))]
    [MapProperty(nameof(Role.IsBuiltIn), nameof(RoleDto.IsSystem))]
    [MapperIgnoreSource(nameof(Role.OwnerLevelId))]
    [MapperIgnoreSource(nameof(Role.AssignableLevelId))]
    [MapperIgnoreSource(nameof(Role.RolePolicies))]
    [MapperIgnoreSource(nameof(Role.UserRoles))]
    [MapperIgnoreSource(nameof(Role.CreatedAt))]
    [MapperIgnoreSource(nameof(Role.CreatedBy))]
    [MapperIgnoreSource(nameof(Role.UpdatedAt))]
    [MapperIgnoreSource(nameof(Role.UpdatedBy))]
    public static partial RoleDto ToDto(Role entity);

    /// <summary>Maps a DTO to a role; the repository sets the levels.</summary>
    [MapProperty(nameof(RoleDto.TenantId), nameof(Role.OwnerScopeId))]
    [MapProperty(nameof(RoleDto.IsSystem), nameof(Role.IsBuiltIn))]
    [MapperIgnoreTarget(nameof(Role.OwnerLevelId))]
    [MapperIgnoreTarget(nameof(Role.AssignableLevelId))]
    [MapperIgnoreTarget(nameof(Role.RolePolicies))]
    [MapperIgnoreTarget(nameof(Role.UserRoles))]
    [MapperIgnoreTarget(nameof(Role.CreatedAt))]
    [MapperIgnoreTarget(nameof(Role.CreatedBy))]
    [MapperIgnoreTarget(nameof(Role.UpdatedAt))]
    [MapperIgnoreTarget(nameof(Role.UpdatedBy))]
    public static partial Role ToEntity(RoleDto dto);
}
