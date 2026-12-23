using System.Linq.Expressions;
using System.Reflection;
using GroundUp.Core.Entities;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Configuration;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Repositories;

/// <summary>
/// <see cref="IRecordAccessTagger"/> over the context that holds the secured records (GU-40, gap Q1): an event's record of a
/// secured type (matched by name: <c>IssueDto</c>'s events name <c>Issue</c>) is read for its scope and access key, in the
/// change's request and transaction. A record deleted in the request is tagged from where it sat.
/// </summary>
public sealed class RecordAccessTagger : IRecordAccessTagger
{
    private static readonly MethodInfo TagOfMethod = typeof(RecordAccessTagger)
        .GetMethod(nameof(TagOfCoreAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly DbContext _context;
    private readonly RecordSecurity _security;

    /// <summary>Initializes a new instance of the <see cref="RecordAccessTagger"/> class.</summary>
    public RecordAccessTagger(DbContext context, RecordSecurity security)
    {
        _context = context;
        _security = security;
    }

    /// <inheritdoc />
    public async Task<RecordAccessTag?> TagAsync(string recordType, string? recordId, CancellationToken cancellationToken = default)
    {
        var type = _security.Options.SecuredTypes.FirstOrDefault(s => s.ItemType == recordType);
        if (type is null || !Guid.TryParse(recordId, out var id))
        {
            return null;
        }

        if (_security.DeletedPlace(type.ItemType, id) is { } deleted)
        {
            return deleted;
        }

        return await (Task<RecordAccessTag?>)TagOfMethod.MakeGenericMethod(type.ClrType).Invoke(this, [type, id, cancellationToken])!;
    }

    private async Task<RecordAccessTag?> TagOfCoreAsync<TEntity>(SecuredType type, Guid id, CancellationToken cancellationToken)
        where TEntity : BaseEntity, ITenantEntity
    {
        var typed = (SecuredType<TEntity>)type;
        var record = Expression.Parameter(typeof(TEntity), "record");
        var tag = Expression.Lambda<Func<TEntity, RecordAccessTag>>(
            Expression.New(
                typeof(RecordAccessTag).GetConstructors()[0],
                ExpressionRebinder.Inline(typed.Scope, record),
                ExpressionRebinder.Inline(typed.AccessKey, record)),
            record);
        return await _context.Set<TEntity>().AsNoTracking().Where(e => e.Id == id).Select(tag).FirstOrDefaultAsync(cancellationToken);
    }
}
