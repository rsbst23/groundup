using System.Linq.Expressions;

namespace GroundUp.Security.Repositories;

/// <summary>Inlines a one-parameter lambda's body with its parameter replaced, so composed filters translate to SQL.</summary>
internal sealed class ExpressionRebinder : ExpressionVisitor
{
    private readonly ParameterExpression _parameter;
    private readonly Expression _replacement;

    private ExpressionRebinder(ParameterExpression parameter, Expression replacement)
    {
        _parameter = parameter;
        _replacement = replacement;
    }

    /// <summary><paramref name="lambda"/>'s body with its only parameter replaced by <paramref name="argument"/>.</summary>
    public static Expression Inline(LambdaExpression lambda, Expression argument)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        ArgumentNullException.ThrowIfNull(argument);
        if (lambda.Parameters.Count != 1)
        {
            throw new ArgumentException("A one-parameter lambda is required.", nameof(lambda));
        }

        return new ExpressionRebinder(lambda.Parameters[0], argument).Visit(lambda.Body);
    }

    /// <inheritdoc />
    protected override Expression VisitParameter(ParameterExpression node) => node == _parameter ? _replacement : node;
}
