using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Auth.Repositories.Mappers;

/// <summary>
/// Mapperly mapper for <see cref="Policy"/> and <see cref="PolicyDto"/>. Until the DTOs move to
/// scopes (GU-105 task 6), <see cref="PolicyDto.TenantId"/> carries the owner scope.
/// </summary>
[Mapper]
public static partial class AuthPolicyMapper
{
    /// <summary>Maps a policy to its DTO.</summary>
    [MapProperty(nameof(Policy.OwnerScopeId), nameof(PolicyDto.TenantId))]
    [MapperIgnoreSource(nameof(Policy.OwnerLevelId))]
    [MapperIgnoreSource(nameof(Policy.RolePolicies))]
    [MapperIgnoreSource(nameof(Policy.PolicyPermissions))]
    [MapperIgnoreSource(nameof(Policy.CreatedAt))]
    [MapperIgnoreSource(nameof(Policy.CreatedBy))]
    [MapperIgnoreSource(nameof(Policy.UpdatedAt))]
    [MapperIgnoreSource(nameof(Policy.UpdatedBy))]
    public static partial PolicyDto ToDto(Policy entity);

    /// <summary>Maps a DTO to a policy; the repository sets the level.</summary>
    [MapProperty(nameof(PolicyDto.TenantId), nameof(Policy.OwnerScopeId))]
    [MapperIgnoreTarget(nameof(Policy.OwnerLevelId))]
    [MapperIgnoreTarget(nameof(Policy.RolePolicies))]
    [MapperIgnoreTarget(nameof(Policy.PolicyPermissions))]
    [MapperIgnoreTarget(nameof(Policy.CreatedAt))]
    [MapperIgnoreTarget(nameof(Policy.CreatedBy))]
    [MapperIgnoreTarget(nameof(Policy.UpdatedAt))]
    [MapperIgnoreTarget(nameof(Policy.UpdatedBy))]
    public static partial Policy ToEntity(PolicyDto dto);
}
