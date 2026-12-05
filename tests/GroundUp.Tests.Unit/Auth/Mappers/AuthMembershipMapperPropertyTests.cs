using GroundUp.Auth.Core.Enums;
using FsCheck;
using FsCheck.Xunit;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Repositories.Mappers;

namespace GroundUp.Tests.Unit.Auth.Mappers;

/// <summary>
/// Property-based tests for <see cref="AuthMembershipMapper"/> round-trip correctness.
/// Validates: Requirements 13.6
/// </summary>
public sealed class AuthMembershipMapperPropertyTests
{
    /// <summary>
    /// Property 1: Mapper round-trip preserves entity fields.
    /// For any Membership with valid field values, ToDto(entity) produces a UserTenantDto with matching
    /// Id, UserId, TenantId (the scope, GU-105), ExternalUserId, Status. Then ToEntity(dto) produces a Membership
    /// with matching fields.
    /// **Validates: Requirements 13.6**
    /// </summary>
    [Property(MaxTest = 100)]
    public Property RoundTrip_PreservesAllDtoFields(
        Guid id,
        Guid userId,
        Guid tenantId,
        NonNull<string> externalUserId,
        bool isActive)
    {
        // Covers a non-default status as well as the default.
        var status = isActive ? MembershipStatus.Active : MembershipStatus.Pending;
        var entity = new Membership
        {
            Id = id,
            UserId = userId,
            ScopeId = tenantId,
            ExternalUserId = externalUserId.Get,
            Status = status
        };

        var dto = AuthMembershipMapper.ToDto(entity);
        var roundTripped = AuthMembershipMapper.ToEntity(dto);

        return (dto.Id == id
            && dto.UserId == userId
            && dto.TenantId == tenantId
            && dto.ExternalUserId == externalUserId.Get
            && dto.Status == status
            && roundTripped.Id == id
            && roundTripped.UserId == userId
            && roundTripped.ScopeId == tenantId
            && roundTripped.ExternalUserId == externalUserId.Get
            && roundTripped.Status == status)
            .ToProperty();
    }
}
