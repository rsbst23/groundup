using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using Riok.Mapperly.Abstractions;

namespace GroundUp.Auth.Repositories.Mappers;

/// <summary>
/// Mapperly mapper for <see cref="Membership"/> and <see cref="UserTenantDto"/>. Until the DTOs move
/// to scopes (GU-105 task 6), <see cref="UserTenantDto.TenantId"/> carries the membership's scope.
/// </summary>
[Mapper]
public static partial class AuthMembershipMapper
{
    /// <summary>Maps a membership to its DTO.</summary>
    [MapProperty(nameof(Membership.ScopeId), nameof(UserTenantDto.TenantId))]
    [MapperIgnoreSource(nameof(Membership.LevelId))]
    [MapperIgnoreSource(nameof(Membership.ParentMembershipId))]
    [MapperIgnoreSource(nameof(Membership.ParentMembership))]
    [MapperIgnoreSource(nameof(Membership.User))]
    [MapperIgnoreSource(nameof(Membership.CreatedAt))]
    [MapperIgnoreSource(nameof(Membership.CreatedBy))]
    [MapperIgnoreSource(nameof(Membership.UpdatedAt))]
    [MapperIgnoreSource(nameof(Membership.UpdatedBy))]
    public static partial UserTenantDto ToDto(Membership entity);

    /// <summary>Maps a DTO to a membership; the repository sets the level.</summary>
    [MapProperty(nameof(UserTenantDto.TenantId), nameof(Membership.ScopeId))]
    [MapperIgnoreSource(nameof(UserTenantDto.IsActive))]
    [MapperIgnoreTarget(nameof(Membership.LevelId))]
    [MapperIgnoreTarget(nameof(Membership.ParentMembershipId))]
    [MapperIgnoreTarget(nameof(Membership.ParentMembership))]
    [MapperIgnoreTarget(nameof(Membership.User))]
    [MapperIgnoreTarget(nameof(Membership.CreatedAt))]
    [MapperIgnoreTarget(nameof(Membership.CreatedBy))]
    [MapperIgnoreTarget(nameof(Membership.UpdatedAt))]
    [MapperIgnoreTarget(nameof(Membership.UpdatedBy))]
    public static partial Membership ToEntity(UserTenantDto dto);

    /// <summary>Maps a membership to its scoped DTO (GU-105).</summary>
    [MapperIgnoreSource(nameof(Membership.ParentMembership))]
    [MapperIgnoreSource(nameof(Membership.User))]
    [MapperIgnoreSource(nameof(Membership.CreatedAt))]
    [MapperIgnoreSource(nameof(Membership.CreatedBy))]
    [MapperIgnoreSource(nameof(Membership.UpdatedAt))]
    [MapperIgnoreSource(nameof(Membership.UpdatedBy))]
    public static partial MembershipDto ToMembershipDto(Membership entity);

    /// <summary>Maps a scoped DTO to a membership (GU-105).</summary>
    [MapperIgnoreSource(nameof(MembershipDto.IsActive))]
    [MapperIgnoreTarget(nameof(Membership.ParentMembership))]
    [MapperIgnoreTarget(nameof(Membership.User))]
    [MapperIgnoreTarget(nameof(Membership.CreatedAt))]
    [MapperIgnoreTarget(nameof(Membership.CreatedBy))]
    [MapperIgnoreTarget(nameof(Membership.UpdatedAt))]
    [MapperIgnoreTarget(nameof(Membership.UpdatedBy))]
    public static partial Membership ToEntity(MembershipDto dto);
}
