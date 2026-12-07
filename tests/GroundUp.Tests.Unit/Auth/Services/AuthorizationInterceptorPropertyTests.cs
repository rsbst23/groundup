using FsCheck;
using FsCheck.Xunit;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Authorization;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Attributes;
using GroundUp.Core.Results;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// Property-based tests for <see cref="AuthorizationInterceptor{TInterface}"/>.
/// Feature: phase-9c-permission-service
/// </summary>
[Trait("Category", "Property")]
public sealed class AuthorizationInterceptorPropertyTests
{
    /// <summary>
    /// Feature: phase-9c-permission-service, Property 4:
    /// Authorization proxy enforces AND semantics for [RequiresPermission].
    /// For any service interface method decorated with [RequiresPermission(perm1, perm2, ...)]
    /// and any user with a resolved permission set P, the proxy allows iff required ⊆ P.
    /// **Validates: Requirements 4.1, 4.2, 4.3**
    /// </summary>
    [Property(MaxTest = 200, DisplayName = "Feature: phase-9c-permission-service, Property 4: AND semantics for RequiresPermission")]
    public Property RequiresPermission_EnforcesAndSemantics()
    {
        return Prop.ForAll(
            PermissionScenarioArbitrary(),
            scenario =>
            {
                // Arrange
                var userId = Guid.NewGuid();
                var permissionService = Substitute.For<IPermissionService>();
                var currentUser = Substitute.For<ICurrentUser>();
                var implementation = Substitute.For<IPermissionTestService>();

                currentUser.UserId.Returns(userId);
                var held = new HashSet<string>(scenario.UserPermissions, StringComparer.Ordinal);
                permissionService.HasPermissionAsync(userId, Arg.Any<string>(), Arg.Any<CancellationToken>())
                    .Returns(call => held.Contains(call.ArgAt<string>(1)));

                implementation.RequiresAllAsync()
                    .Returns(OperationResult<string>.Ok("success"));

                var proxy = AuthorizationInterceptor<IPermissionTestService>.Create(
                    implementation, permissionService, currentUser);

                // Act
                var result = proxy.RequiresAllAsync().GetAwaiter().GetResult();

                // The required permissions are "perm.a" and "perm.b" (defined on the interface)
                var required = new HashSet<string>(StringComparer.Ordinal) { "perm.a", "perm.b" };
                var userPerms = new HashSet<string>(scenario.UserPermissions, StringComparer.Ordinal);
                var shouldAllow = required.IsSubsetOf(userPerms);

                // Assert
                if (shouldAllow)
                {
                    return (result.Success && result.Data == "success").ToProperty();
                }
                else
                {
                    return (!result.Success && result.StatusCode == 403).ToProperty();
                }
            });
    }

    /// <summary>
    /// Feature: phase-9c-permission-service, Property 5 (GU-105):
    /// A [RequiresSystemAdmin] method is invoked exactly when the caller is a System Admin; otherwise
    /// it is refused with 403 ROLE_REQUIRED, without calling the implementation.
    /// </summary>
    [Property(MaxTest = 50, DisplayName = "Feature: phase-9c-permission-service, Property 5: RequiresSystemAdmin allows System Admins only")]
    public Property RequiresSystemAdmin_AllowsSystemAdminsOnly(bool isSystemAdmin)
    {
        var userId = Guid.NewGuid();
        var permissionService = Substitute.For<IPermissionService>();
        var currentUser = Substitute.For<ICurrentUser>();
        var implementation = Substitute.For<IRoleTestService>();
        currentUser.UserId.Returns(userId);
        permissionService.IsSystemAdminAsync(userId, Arg.Any<CancellationToken>()).Returns(isSystemAdmin);
        implementation.RequiresAnyRoleAsync().Returns(OperationResult<string>.Ok("role-success"));
        var proxy = AuthorizationInterceptor<IRoleTestService>.Create(implementation, permissionService, currentUser);

        var result = proxy.RequiresAnyRoleAsync().GetAwaiter().GetResult();

        return (isSystemAdmin
            ? result.Success && result.Data == "role-success"
            : !result.Success && result.StatusCode == 403 && result.ErrorCode == GroundUp.Core.ErrorCodes.RoleRequired
                && implementation.ReceivedCalls().Count() == 0).ToProperty();
    }
    /// <summary>
    /// Feature: phase-9c-permission-service, Property 7:
    /// Proxy pass-through for undecorated methods.
    /// For any user permission state, invoking undecorated methods always passes through.
    /// **Validates: Requirements 4.6, 6.3**
    /// </summary>
    [Property(MaxTest = 200, DisplayName = "Feature: phase-9c-permission-service, Property 7: Pass-through for undecorated methods")]
    public Property UndecoratedMethods_AlwaysPassThrough()
    {
        return Prop.ForAll(
            Arb.From<NonEmptyArray<string>>(),
            randomPerms =>
            {
                // Arrange
                var userId = Guid.NewGuid();
                var permissionService = Substitute.For<IPermissionService>();
                var currentUser = Substitute.For<ICurrentUser>();
                var implementation = Substitute.For<IPassThroughTestService>();

                currentUser.UserId.Returns(userId);

                // Give the user random permissions (shouldn't matter for undecorated methods)
                var userPermissions = new HashSet<string>(
                    randomPerms.Get.Where(s => s != null),
                    StringComparer.Ordinal);
                permissionService.HasPermissionAsync(userId, Arg.Any<string>(), Arg.Any<CancellationToken>())
                    .Returns(call => userPermissions.Contains(call.ArgAt<string>(1)));

                implementation.UndecoratedMethodAsync()
                    .Returns(OperationResult<string>.Ok("pass-through"));

                var proxy = AuthorizationInterceptor<IPassThroughTestService>.Create(
                    implementation, permissionService, currentUser);

                // Act
                var result = proxy.UndecoratedMethodAsync().GetAwaiter().GetResult();

                // Assert — undecorated methods always pass through regardless of permissions
                return (result.Success && result.Data == "pass-through").ToProperty();
            });
    }

    // --- Test interfaces ---

    public interface IPermissionTestService
    {
        [RequiresPermission("perm.a", "perm.b")]
        Task<OperationResult<string>> RequiresAllAsync();
    }

    public interface IRoleTestService
    {
        [RequiresSystemAdmin]
        Task<OperationResult<string>> RequiresAnyRoleAsync();
    }

    public interface IPassThroughTestService
    {
        Task<OperationResult<string>> UndecoratedMethodAsync();
    }

    // --- Arbitraries ---

    private static Arbitrary<PermissionScenario> PermissionScenarioArbitrary()
    {
        // Generate random user permission sets (0-10 permissions)
        // from a pool that includes the required ones ("perm.a", "perm.b") and extras
        var allPossiblePerms = new[] { "perm.a", "perm.b", "perm.c", "perm.d", "perm.e", "other.x", "other.y", "other.z" };

        var gen = from count in Gen.Choose(0, 8)
                  from perms in Gen.ArrayOf(count, Gen.Elements(allPossiblePerms))
                  select new PermissionScenario(perms.Distinct().ToList());

        return gen.ToArbitrary();
    }

    // --- Data models ---

    private sealed record PermissionScenario(List<string> UserPermissions);
}
