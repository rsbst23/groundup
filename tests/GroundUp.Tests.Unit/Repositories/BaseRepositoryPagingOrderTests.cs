using GroundUp.Core.Models;
using GroundUp.Tests.Unit.Repositories.TestHelpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GroundUp.Tests.Unit.Repositories;

/// <summary>
/// A page is always taken from an ordered query: without a sort the rows of a page could change from one call to the
/// next, so a list could skip or repeat rows. When the caller gives no sort, <c>BaseRepository</c> orders by <c>Id</c>
/// (UUID v7, creation order), and breaks ties of any sort with it. EF's own warning for an unordered page is made an
/// error here, so the test fails if any list path pages without an order.
/// </summary>
public sealed class BaseRepositoryPagingOrderTests : IDisposable
{
    private readonly TestDbContext _context;
    private readonly TestRepository _repository;

    public BaseRepositoryPagingOrderTests()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Throw(CoreEventId.RowLimitingOperationWithoutOrderByWarning))
            .Options;
        _context = new TestDbContext(options);
        _repository = new TestRepository(_context);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task GetAllAsync_NoSort_PagesInIdOrder()
    {
        var ids = await SeedAsync(5);

        var first = await _repository.GetAllAsync(new FilterParams { PageNumber = 1, PageSize = 2 });
        var second = await _repository.GetAllAsync(new FilterParams { PageNumber = 2, PageSize = 2 });

        Assert.True(first.Success, first.Message);
        Assert.Equal(ids.Order().Take(2), first.Data!.Items.Select(i => i.Id));
        Assert.Equal(ids.Order().Skip(2).Take(2), second.Data!.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task GetAllAsync_SortWithTies_BreaksTiesById()
    {
        // Every row has the same score: the sort alone does not order them
        var ids = await SeedAsync(4, score: 7);

        var result = await _repository.GetAllAsync(new FilterParams { PageNumber = 1, PageSize = 4, SortBy = "Score" });

        Assert.True(result.Success, result.Message);
        Assert.Equal(ids.Order(), result.Data!.Items.Select(i => i.Id));
    }

    private async Task<List<Guid>> SeedAsync(int count, int? score = null)
    {
        // Added in an order other than their ids', so a match is not the insertion order by chance
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        foreach (var (id, index) in ids.OrderByDescending(id => id).Select((id, index) => (id, index)))
        {
            _context.TestEntities.Add(new TestEntity { Id = id, Name = $"Item {index}", Score = score ?? index });
        }

        await _context.SaveChangesAsync();
        return ids;
    }
}
