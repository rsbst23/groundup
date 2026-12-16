using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

/// <summary>Builds permission definitions for the convention tests.</summary>
internal static class PermissionDefinitions
{
    /// <summary>A description long enough for the convention (at least 60 characters).</summary>
    public const string LongEnough =
        "Lets someone do the thing from its page. Does not include reading it. Usually held with Read.";

    /// <summary>A definition that follows the convention, with the given key and level.</summary>
    public static PermissionDefinition Valid(
        string key,
        PermissionAccessLevel level,
        params string[] requires)
        => new(key, "A Name", LongEnough, "A note for the translator.", level, requires);

    /// <summary>A valid read definition (so tests can name a key without caring about its level).</summary>
    public static PermissionDefinition Read(string key, params string[] requires)
        => Valid(key, PermissionAccessLevel.Read, requires);

    /// <summary>A provider that returns the given definitions.</summary>
    public static IPermissionDefinitionProvider Provider(params PermissionDefinition[] definitions)
        => new FixedProvider(definitions);

    private sealed class FixedProvider(IReadOnlyList<PermissionDefinition> definitions) : IPermissionDefinitionProvider
    {
        public IReadOnlyList<PermissionDefinition> GetDefinitions() => definitions;
    }
}
