using FluentAssertions;
using GroundUp.Core.Entities;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security;
using GroundUp.Security.Core.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GroundUp.Tests.Unit.Security;

/// <summary><see cref="SecurityBuilder"/>'s checks (GU-40, E1) and <see cref="SettingsAccessModeProvider"/>'s defaults.</summary>
public sealed class SecurityBuilderTests
{
    [Fact]
    public void Build_AContainerAndASecuredType_KeepTheirSetup()
    {
        var options = new SecurityBuilder()
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "folder", () => "folders"))
            .Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).InContainer<Folder>()
                .Permissions("r", "c", "u", "d").Mode(AccessMode.Implied))
            .Build();

        var doc = options.Secured<Doc>();
        doc.ContainerItemType.Should().Be(nameof(Folder));
        doc.UsesRecordGrants.Should().BeFalse();
        doc.DefaultMode.Should().Be(AccessMode.Implied);
        doc.DefaultRecompute.Should().Be(RecomputeMode.Immediate);
        options.Container(nameof(Folder))!.Singular().Should().Be("folder");
        options.SecuredOf(typeof(Folder)).Should().BeNull();
    }

    [Fact]
    public void Secure_AContainerNotNamedFirst_OrAnotherScopeLevel_IsRefused()
    {
        var unnamed = () => new SecurityBuilder()
            .Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).InContainer<Folder>().Permissions("r", "c", "u", "d"));
        unnamed.Should().Throw<InvalidOperationException>().WithMessage("*Container<Folder>*");

        var level = () => new SecurityBuilder()
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "f", () => "fs"))
            .Secure<Doc>(s => s.Scope(d => d.TeamId, "case").AccessKey(d => d.FolderId).InContainer<Folder>().Permissions("r", "c", "u", "d"));
        level.Should().Throw<InvalidOperationException>().WithMessage("*scope level*");
    }

    [Fact]
    public void Secure_BothOrNeitherOfContainerAndRecordGrants_OrNoPermissions_IsRefused()
    {
        var neither = () => new SecurityBuilder().Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).Permissions("r", "c", "u", "d"));
        neither.Should().Throw<InvalidOperationException>().WithMessage("*exactly one*");

        var noPermissions = () => new SecurityBuilder().Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).RecordGrants());
        noPermissions.Should().Throw<InvalidOperationException>().WithMessage("*Permissions*");
    }

    [Fact]
    public void Build_TheSameTypeOrStoredNameTwice_IsRefused()
    {
        var twice = () => new SecurityBuilder()
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "f", () => "fs"))
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "f", () => "fs"));
        twice.Should().Throw<InvalidOperationException>();

        var sameName = () => new SecurityBuilder()
            .Container<Folder>(c => c.Parent(f => f.ParentId).Scope(f => f.TeamId, "team").Named(() => "f", () => "fs"))
            .Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).RecordGrants().Permissions("r", "c", "u", "d").StoredAs(nameof(Folder)));
        sameName.Should().Throw<InvalidOperationException>().WithMessage("*used twice*");
    }

    [Fact]
    public void Secured_ATypeNotNamed_Throws()
    {
        new SecurityBuilder().Build().Invoking(o => o.Secured<Doc>()).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Modes_WithoutSettings_TheSetupsDefaults_OrOffWithoutARealResolver()
    {
        var type = new SecurityBuilder()
            .Secure<Doc>(s => s.Scope(d => d.TeamId, "team").AccessKey(d => d.FolderId).RecordGrants().Permissions("r", "c", "u", "d").Mode(AccessMode.Implied))
            .Build().Secured<Doc>();
        var scope = new ScopeRef(Guid.NewGuid(), Guid.NewGuid());

        var noSettings = new ServiceCollection().BuildServiceProvider();
        var provider = new SettingsAccessModeProvider(Substitute.For<IRecordAccessResolver>(), noSettings);
        (await provider.GetModeAsync(type, scope)).Should().Be(AccessMode.Implied);
        (await provider.GetRecomputeAsync(type, scope)).Should().Be(RecomputeMode.Immediate);
        (await new SettingsAccessModeProvider(new SecurityOffRecordAccessResolver(), noSettings).GetModeAsync(type, scope)).Should().Be(AccessMode.Off);
    }

    public sealed class Folder : BaseEntity
    {
        public Guid? ParentId { get; set; }

        public Guid TeamId { get; set; }
    }

    public sealed class Doc : BaseEntity, ITenantEntity
    {
        public Guid TenantId { get; set; }

        public Guid TeamId { get; set; }

        public Guid? FolderId { get; set; }
    }
}
