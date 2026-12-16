using System.Reflection;
using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

/// <summary>Public providers for the scanner tests. They live in the test assembly, which the framework scan never reads.</summary>
public sealed class ScannerSoundProvider : IPermissionDefinitionProvider
{
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => [Read("orders.read")];
}

public sealed class ScannerProviderNeedingArguments(string unused) : IPermissionDefinitionProvider
{
    public string Unused { get; } = unused;

    public IReadOnlyList<PermissionDefinition> GetDefinitions() => [];
}

public abstract class ScannerAbstractProvider : IPermissionDefinitionProvider
{
    public abstract IReadOnlyList<PermissionDefinition> GetDefinitions();
}

public sealed class PermissionProviderScannerTests
{
    private static readonly Assembly ThisAssembly = typeof(ScannerSoundProvider).Assembly;

    [Fact]
    public void Scan_PublicProvider_IsCreatedAndItsDefinitionsAreValidated()
    {
        var scan = PermissionProviderScanner.Scan([ThisAssembly]);

        scan.Providers.Select(p => p.GetType()).Should().Contain(typeof(ScannerSoundProvider));
    }

    [Fact]
    public void Scan_ProviderWithoutAParameterlessConstructor_IsReportedNotSkipped()
    {
        var scan = PermissionProviderScanner.Scan([ThisAssembly]);

        scan.Problems.Should().ContainSingle(p => p.Contains(nameof(ScannerProviderNeedingArguments)));
        scan.Providers.Select(p => p.GetType()).Should().NotContain(typeof(ScannerProviderNeedingArguments));
    }

    [Fact]
    public void Scan_AbstractProvider_IsIgnored()
    {
        var scan = PermissionProviderScanner.Scan([ThisAssembly]);

        scan.Problems.Should().NotContain(p => p.Contains(nameof(ScannerAbstractProvider)));
    }

    [Fact]
    public void Scan_AssemblyWithNoProvider_HasNoProblems()
    {
        var scan = PermissionProviderScanner.Scan([typeof(string).Assembly]);

        scan.Providers.Should().BeEmpty();
        scan.Problems.Should().BeEmpty();
    }

    [Fact]
    public void Scan_SameAssemblyTwice_CreatesEachProviderOnce()
    {
        var scan = PermissionProviderScanner.Scan([ThisAssembly, ThisAssembly]);

        scan.Providers.Count(p => p is ScannerSoundProvider).Should().Be(1);
    }

    [Fact]
    public void Scan_Null_Throws()
        => FluentActions.Invoking(() => PermissionProviderScanner.Scan(null!)).Should().Throw<ArgumentNullException>();
}
