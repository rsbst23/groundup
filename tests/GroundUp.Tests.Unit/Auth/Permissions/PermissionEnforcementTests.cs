using System.Reflection;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Services;
using GroundUp.Core.Attributes;

namespace GroundUp.Tests.Unit.Auth.Permissions;

/// <summary>
/// GU-118 D12: a key is added when something enforces it. Every permission the framework defines must be
/// checked somewhere, and every key a service interface requires must be defined, so the catalogue never
/// offers a permission that does nothing or a check against a key nobody can grant.
/// </summary>
public sealed class PermissionEnforcementTests
{
    /// <summary>
    /// Keys checked in code rather than by an attribute: the role-grant rules, member removal, entering and
    /// listing scopes from above, and the settings authorizer. Each is named where it is checked.
    /// </summary>
    private static readonly string[] CheckedInCode =
    [
        PermissionKeysAuth.RolesAssign,            // RoleGrantPolicy
        PermissionKeysAuth.MembersCreate,          // MemberManagementService.CheckAddHereAsync (add one, add several, the candidates)
        PermissionKeysAuth.MembersDelete,          // MemberManagementService.RemoveMemberAsync
        PermissionKeysAuth.ScopesDelegate,         // ScopeRightFinder, ScopeEntryRule, ScopeDirectoryService, SettingsAuthorizer
        PermissionKeysAuth.SettingsRead,           // SettingsAuthorizer, SettingsService
        PermissionKeysAuth.SettingsUpdate,         // SettingsAuthorizer
        PermissionKeysAuth.SettingsDelete,         // SettingsAuthorizer
        PermissionKeysAuth.SettingsBelowRead,      // SettingsAuthorizer
        PermissionKeysAuth.SettingsBelowUpdate,    // SettingsAuthorizer
        PermissionKeysAuth.SettingsBelowDelete,    // SettingsAuthorizer
        PermissionKeysAuth.EventsRead,             // ScopeWideAuthorizer, through EventsService (GU-125)
        PermissionKeysAuth.EventsRetry,            // ScopeWideAuthorizer, through EventsService (GU-125)
        PermissionKeysAuth.AuditRead,              // ScopeWideAuthorizer, through AuditService (GU-39)
        PermissionKeysAuth.SecurityGrantsRead,     // AccessGrantService, at the item's scope (GU-40)
        PermissionKeysAuth.SecurityGrantsCreate,   // AccessGrantService (GU-40)
        PermissionKeysAuth.SecurityGrantsDelete,   // AccessGrantService (GU-40)
        PermissionKeysAuth.SecurityGrantsApply     // AccessGrantService (GU-40)
    ];

    private static readonly PermissionCatalog Catalog = new([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions(), new EventsPermissionDefinitions(), new AuditPermissionDefinitions(), new SecurityPermissionDefinitions()]);

    private static IReadOnlyList<string> KeysRequiredByAttributes()
        => typeof(AuthServiceCollectionExtensions).Assembly.GetTypes()
            .Where(t => t.IsInterface)
            .SelectMany(t => t.GetMethods())
            .SelectMany(m => m.GetCustomAttributes<RequiresPermissionAttribute>())
            .SelectMany(a => a.Permissions)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void EveryKeyAnAttributeRequires_IsDefined()
    {
        var undefined = KeysRequiredByAttributes().Where(k => Catalog.Find(k) is null).ToList();

        undefined.Should().BeEmpty("a [RequiresPermission] on a service interface names a key nobody can grant");
    }

    [Fact]
    public void EveryDefinedKey_IsEnforcedByAnAttributeOrInCode()
    {
        var enforced = KeysRequiredByAttributes().Concat(CheckedInCode).ToHashSet(StringComparer.Ordinal);

        var inert = Catalog.All.Select(d => d.Key).Where(k => !enforced.Contains(k)).ToList();

        inert.Should().BeEmpty("a permission is added when something enforces it (GU-118 D12); these guard nothing");
    }

    [Fact]
    public void EveryKeyCheckedInCode_IsDefined()
        => CheckedInCode.Where(k => Catalog.Find(k) is null).Should().BeEmpty();

    [Fact]
    public void PermissionKeysAuth_HasAConstantForEveryDefinitionAndNoOthers()
    {
        var constants = typeof(PermissionKeysAuth).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true, FieldType.Name: "String" })
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        constants.Should().BeEquivalentTo(Catalog.All.Select(d => d.Key));
    }
}
