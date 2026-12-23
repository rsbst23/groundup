using FluentAssertions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Entities;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Data.Postgres;
using GroundUp.Security.Repositories;
using GroundUp.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace GroundUp.Tests.Integration.Security;

/// <summary>
/// Object-level security on a plain context in a database of its own, as a case database would be (GU-40,
/// Requirement 10): each database's grants decide for its records; the modes (Off, Implied, Explicit, mixed in one
/// list); single-record grants; system access. Access resolution and modes are stand-ins here; the HTTP tests use the
/// auth module.
/// </summary>
[Collection("Postgres")]
public sealed class CaseDatabaseSecurityTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly ScopeLevelDto CaseLevel = new(Guid.NewGuid(), "case", "Case", null, null, true, true, 2);
    private readonly PostgresFixture _fixture;
    private readonly Guid _reviewer = Guid.NewGuid();
    private readonly Guid _reviewerPolicy = Guid.NewGuid();
    private readonly Guid _privileged = Guid.NewGuid();
    private readonly SecurityOptions _options = new SecurityBuilder()
        .Container<CaseFolder>(c => c.Parent(f => f.ParentId).Scope(f => f.CaseId, "case").Named(() => "level", () => "levels"))
        .Secure<CaseDocument>(s => s.Scope(d => d.CaseId, "case").AccessKey(d => d.FolderId).InContainer<CaseFolder>()
            .Permissions("docs.read", "docs.create", "docs.update", "docs.delete"))
        .Secure<CaseNote>(s => s.Scope(n => n.CaseId, "case").AccessKey(n => n.AccessKey).RecordGrants()
            .Permissions("docs.read", "docs.create", "docs.update", "docs.delete"))
        .Build();
    private readonly FakeModes _modes = new();
    private readonly RecordAccessScope _accessScope = new();

    public CaseDatabaseSecurityTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task TwoCaseDatabases_EachUsesItsOwnGrants()
    {
        await using var first = await CaseDatabaseAsync();
        await using var second = await CaseDatabaseAsync();
        var caseId = Guid.NewGuid();
        var inFirst = await FolderWithDocumentAsync(first, caseId, "First");
        await FolderWithDocumentAsync(second, caseId, "Second");
        await GrantAsync(first, caseId, inFirst, _reviewer, _reviewerPolicy);

        (await TitlesAsync(first, caseId)).Should().Equal("First");
        (await TitlesAsync(second, caseId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Modes_OffShowsEverything_ImpliedEverythingButTheDenied_AndMixedInOneList()
    {
        await using var db = await CaseDatabaseAsync();
        Guid explicitCase = Guid.NewGuid(), impliedCase = Guid.NewGuid();
        await FolderWithDocumentAsync(db, explicitCase, "Explicit, no grant");
        var denied = await FolderWithDocumentAsync(db, impliedCase, "Implied, denied");
        await FolderWithDocumentAsync(db, impliedCase, "Implied, open");
        await GrantAsync(db, impliedCase, denied, _reviewer, _privileged);

        _modes.Set(explicitCase, AccessMode.Off);
        _modes.Set(impliedCase, AccessMode.Off);
        (await TitlesAsync(db, null)).Should().HaveCount(3);

        _modes.Set(explicitCase, AccessMode.Explicit);
        _modes.Set(impliedCase, AccessMode.Implied);
        (await TitlesAsync(db, null)).Should().Equal("Implied, open");
    }

    [Fact]
    public async Task RecordGrants_ARestrictedNoteNeedsAGrant_AndDeletingItRemovesItsGrants()
    {
        await using var db = await CaseDatabaseAsync();
        var caseId = Guid.NewGuid();
        var open = new CaseNote { TenantId = TenantId, CaseId = caseId, Text = "Open" };
        var restricted = new CaseNote { TenantId = TenantId, CaseId = caseId, Text = "Restricted" };
        var hidden = new CaseNote { TenantId = TenantId, CaseId = caseId, Text = "Hidden" };
        db.Notes.AddRange(open, restricted, hidden);
        await db.SaveChangesAsync();
        restricted.AccessKey = restricted.Id;
        hidden.AccessKey = hidden.Id;
        await db.SaveChangesAsync();
        await GrantAsync(db, caseId, restricted.Id, _reviewer, _reviewerPolicy, nameof(CaseNote));

        var notes = await new NoteRepository(db, Security()).ListAsync(caseId);
        notes.Select(n => n.Text).Should().BeEquivalentTo(["Open", "Restricted"]);

        db.Notes.Remove(restricted);
        await db.SaveChangesAsync();
        (await db.Set<AccessGrant>().CountAsync(g => g.ItemId == restricted.Id)).Should().Be(0);
        (await db.Set<EffectiveGrant>().CountAsync(g => g.ItemId == restricted.Id)).Should().Be(0);
    }

    [Fact]
    public async Task AsSystem_SeesEverything_AndOnlyInsideTheBlock()
    {
        await using var db = await CaseDatabaseAsync();
        var caseId = Guid.NewGuid();
        await FolderWithDocumentAsync(db, caseId, "Restricted");

        using (_accessScope.AsSystem("Test sweep"))
        {
            (await TitlesAsync(db, caseId)).Should().Equal("Restricted");
        }

        (await TitlesAsync(db, caseId)).Should().BeEmpty();
    }

    // ---- The case database ----

    private async Task<CaseDbContext> CaseDatabaseAsync()
    {
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = $"case_{Guid.NewGuid():N}" };
        var options = new DbContextOptionsBuilder<CaseDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .AddInterceptors(new AccessChangeInterceptor(_options))
            .Options;
        var db = new CaseDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static async Task<Guid> FolderWithDocumentAsync(CaseDbContext db, Guid caseId, string title)
    {
        var folder = new CaseFolder { TenantId = TenantId, CaseId = caseId, Name = title };
        db.Folders.Add(folder);
        await db.SaveChangesAsync();
        db.Documents.Add(new CaseDocument { TenantId = TenantId, CaseId = caseId, FolderId = folder.Id, Title = title });
        await db.SaveChangesAsync();
        return folder.Id;
    }

    private async Task GrantAsync(CaseDbContext db, Guid caseId, Guid itemId, Guid roleId, Guid policyId, string itemType = nameof(CaseFolder))
    {
        db.Set<AccessGrant>().Add(new AccessGrant { TenantId = TenantId, ScopeId = caseId, ItemType = itemType, ItemId = itemId, RoleId = roleId, PolicyId = policyId });
        await db.SaveChangesAsync();
        await new PostgresAccessRecompute(db, _options).RecomputeAsync(caseId, itemType, [itemId]);
    }

    private async Task<List<string>> TitlesAsync(CaseDbContext db, Guid? caseId)
    {
        var repository = new DocumentRepository(db, Security());
        var page = caseId is Guid c ? await repository.ListAsync(c) : await repository.ListEveryCaseAsync();
        page.Success.Should().BeTrue(page.Message);
        return page.Data!.Items.Select(d => d.Title).Order().ToList();
    }

    /// <summary>The reviewer holds the feature everywhere, with one role; its policy allows read, Privileged denies it.</summary>
    private RecordSecurity Security()
    {
        var resolver = Substitute.For<IRecordAccessResolver>();
        resolver.ResolveAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<ScopeRef>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => new RecordAccess(
                call.Arg<IReadOnlyCollection<ScopeRef>>().Select(s => new ScopeAccess(s, true, [AccessPairKey.Of(s.ScopeId, _reviewer)])).ToList(),
                [_reviewerPolicy],
                [_privileged]));
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync("case", Arg.Any<CancellationToken>()).Returns(CaseLevel);
        return new RecordSecurity(_options, resolver, _modes, _accessScope, levels);
    }

    private static ITenantContext Tenant()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(TenantId);
        return tenant;
    }

    private sealed class FakeModes : IAccessModeProvider
    {
        private readonly Dictionary<Guid, AccessMode> _modes = [];

        public void Set(Guid scopeId, AccessMode mode) => _modes[scopeId] = mode;

        public Task<AccessMode> GetModeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default)
            => Task.FromResult(_modes.GetValueOrDefault(scope.ScopeId, AccessMode.Explicit));

        public Task<RecomputeMode> GetRecomputeAsync(SecuredType type, ScopeRef scope, CancellationToken cancellationToken = default)
            => Task.FromResult(RecomputeMode.Immediate);
    }

    private sealed class DocumentRepository(CaseDbContext db, RecordSecurity security)
        : BaseSecuredRepository<CaseDocument, CaseDocument>(db, Tenant(), d => d, d => d, security)
    {
        public Task<GroundUp.Core.Results.OperationResult<PaginatedData<CaseDocument>>> ListAsync(Guid caseId)
            => GetAllInScopesAsync(new FilterParams { PageSize = 50 }, [caseId], q => q.Where(d => d.CaseId == caseId));

        public Task<GroundUp.Core.Results.OperationResult<PaginatedData<CaseDocument>>> ListEveryCaseAsync()
            => GetAllAsync(new FilterParams { PageSize = 50 });
    }

    private sealed class NoteRepository(CaseDbContext db, RecordSecurity security)
        : BaseSecuredRepository<CaseNote, CaseNote>(db, Tenant(), n => n, n => n, security)
    {
        public async Task<List<CaseNote>> ListAsync(Guid caseId)
            => (await GetAllInScopesAsync(new FilterParams { PageSize = 50 }, [caseId], null)).Data!.Items;
    }
}

/// <summary>A case database's context: not the app's, and not a <c>GroundUpDbContext</c>.</summary>
public sealed class CaseDbContext(DbContextOptions<CaseDbContext> options) : DbContext(options)
{
    public DbSet<CaseFolder> Folders => Set<CaseFolder>();

    public DbSet<CaseDocument> Documents => Set<CaseDocument>();

    public DbSet<CaseNote> Notes => Set<CaseNote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CaseFolder>().ToTable("CaseFolders");
        modelBuilder.Entity<CaseDocument>().ToTable("CaseDocuments");
        modelBuilder.Entity<CaseNote>().ToTable("CaseNotes");
        SecurityModel.Apply(modelBuilder, "Case");
    }
}

/// <summary>A level of a case (a Discover level).</summary>
public sealed class CaseFolder : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    public Guid CaseId { get; set; }

    public Guid? ParentId { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>A document of a case, in a level.</summary>
public sealed class CaseDocument : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    public Guid CaseId { get; set; }

    public Guid? FolderId { get; set; }

    public string Title { get; set; } = string.Empty;
}

/// <summary>A note of a case with single-record grants.</summary>
public sealed class CaseNote : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }

    public Guid CaseId { get; set; }

    public Guid? AccessKey { get; set; }

    public string Text { get; set; } = string.Empty;
}
