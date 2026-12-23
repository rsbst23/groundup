using System.Linq.Expressions;

namespace GroundUp.Core.Security;

/// <summary>
/// The filter, as one expression a query provider translates, that keeps the rows a reader may see of a table whose rows
/// are about records and carry their tag (GU-40, gap Q1): stored events, audit entries. A row is kept when it has no tag,
/// when its record type is not secured, or when its <see cref="RecordVisibility"/> allows its scope and key (the same
/// rule as <see cref="RecordVisibility.Allows"/>).
/// </summary>
public static class RecordVisibilityFilter
{
    /// <summary>The filter over the rows' record type, tag scope and tag key.</summary>
    /// <param name="securedRecordTypes">Every secured type (a tagged row of another type is kept).</param>
    /// <param name="visibilities">The visibility of each secured type found among the rows.</param>
    /// <param name="recordType">The row's record type.</param>
    /// <param name="scope">The row's tag scope; null when untagged.</param>
    /// <param name="key">The row's tag key.</param>
    public static Expression<Func<T, bool>> For<T>(
        IReadOnlyCollection<string> securedRecordTypes,
        IReadOnlyCollection<RecordVisibility> visibilities,
        Expression<Func<T, string?>> recordType,
        Expression<Func<T, Guid?>> scope,
        Expression<Func<T, Guid?>> key)
    {
        ArgumentNullException.ThrowIfNull(securedRecordTypes);
        ArgumentNullException.ThrowIfNull(visibilities);
        var row = Expression.Parameter(typeof(T), "row");
        var type = Rebinder.Inline(recordType, row);
        var s = Rebinder.Inline(scope, row);
        var k = Rebinder.Inline(key, row);
        var secured = securedRecordTypes.ToArray();

        Expression<Func<string?, Guid?, bool>> keep = (t, sc) => sc == null || t == null || !secured.Contains(t);
        var terms = new List<Expression> { Rebinder.Inline2(keep, type, s) };
        foreach (var visibility in visibilities)
        {
            var name = visibility.RecordType;
            Expression<Func<string?, bool>> isType = t => t == name;
            terms.Add(Expression.AndAlso(Rebinder.Inline(isType, type), Allowed(visibility, s, k)));
        }

        return Expression.Lambda<Func<T, bool>>(terms.Aggregate(Expression.OrElse), row);
    }

    private static Expression Allowed(RecordVisibility v, Expression scope, Expression key)
    {
        if (v.IsSystem)
        {
            return Expression.Constant(true);
        }

        var off = v.Scopes.Where(x => x.Mode == AccessMode.Off).Select(x => x.ScopeId).ToArray();
        var implied = v.Scopes.Where(x => x.Mode == AccessMode.Implied && x.FeatureHeld).Select(x => x.ScopeId).ToArray();
        var @explicit = v.Scopes.Where(x => x.Mode == AccessMode.Explicit && x.FeatureHeld).Select(x => x.ScopeId).ToArray();
        var visible = v.VisibleItems.ToArray();
        var denied = v.DeniedItems.ToArray();
        var hide = v.HideRecordsWithoutKey;

        Expression<Func<Guid?, Guid?, bool>> rule = (sc, k) =>
            off.Contains(sc!.Value)
            || (implied.Contains(sc!.Value) && (k == null || !denied.Contains(k!.Value)))
            || (@explicit.Contains(sc!.Value) && ((k == null && !hide) || (k != null && visible.Contains(k!.Value))));
        return Rebinder.Inline2(rule, scope, key);
    }

    private sealed class Rebinder(IReadOnlyDictionary<ParameterExpression, Expression> map) : ExpressionVisitor
    {
        public static Expression Inline(LambdaExpression lambda, Expression argument) =>
            new Rebinder(new Dictionary<ParameterExpression, Expression> { [lambda.Parameters[0]] = argument }).Visit(lambda.Body);

        public static Expression Inline2(LambdaExpression lambda, Expression first, Expression second) =>
            new Rebinder(new Dictionary<ParameterExpression, Expression> { [lambda.Parameters[0]] = first, [lambda.Parameters[1]] = second }).Visit(lambda.Body);

        protected override Expression VisitParameter(ParameterExpression node) => map.TryGetValue(node, out var to) ? to : node;
    }
}
