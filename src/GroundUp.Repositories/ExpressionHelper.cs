using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace GroundUp.Repositories;

/// <summary>
/// Builds LINQ expressions dynamically from string property names and values.
/// Used by <see cref="BaseRepository{TEntity, TDto}"/> to translate
/// <see cref="GroundUp.Core.Models.FilterParams"/> dictionaries into queryable predicates.
/// All expressions are database-agnostic — they translate to SQL via EF Core's query provider.
/// <para>
/// Supports nested property access via dot notation (e.g., "Customer.Name", "Order.Customer.Email").
/// EF Core translates nested member access to SQL JOINs automatically when navigation properties
/// are configured.
/// </para>
/// <para>
/// Design notes:
/// <list type="bullet">
/// <item>Case-insensitive string comparison uses <c>ToLower()</c> which EF Core translates to SQL <c>LOWER()</c>.
/// This is database-agnostic but prevents index usage on the column. For index-friendly case-insensitive
/// queries, use a provider-specific approach (e.g., Postgres citext columns or collation).</item>
/// <item>All predicate methods return an always-true predicate for invalid inputs (unknown property names,
/// unparseable values) rather than throwing. This provides safe degradation — a bad filter parameter
/// results in no filtering for that criterion, not a crash.</item>
/// <item>All date/time parsing uses <see cref="CultureInfo.InvariantCulture"/> for predictable behavior
/// regardless of server locale.</item>
/// <item>An empty value (null, empty or whitespace) in an exact or multi-value filter means "no value" (GU-92B):
/// it matches null, and the empty string for a string field; with other values it combines by OR, so
/// <c>assigneeId IN ('', id)</c> is "unassigned or that person". A non-nullable value type never matches it.
/// The substring and range filters ignore an empty value.</item>
/// </list>
/// </para>
/// </summary>
public static class ExpressionHelper
{
    /// <summary>
    /// Comparable types that support range operations (>=, &lt;=).
    /// </summary>
    private static readonly HashSet<Type> ComparableTypes = new()
    {
        typeof(int), typeof(long), typeof(short), typeof(byte),
        typeof(uint), typeof(ulong), typeof(ushort),
        typeof(float), typeof(double), typeof(decimal),
        typeof(DateTime), typeof(DateTimeOffset),
        typeof(DateOnly), typeof(TimeOnly), typeof(TimeSpan)
    };

    #region Exact Match

    /// <summary>
    /// Builds an exact-match predicate for the specified property.
    /// String properties use case-insensitive comparison.
    /// Non-string properties (Guid, int, DateTime, DateTimeOffset, DateOnly, TimeOnly, bool, enum)
    /// parse the value and compare for equality. Handles nullable property types.
    /// Supports nested properties via dot notation (e.g., "Customer.Name").
    /// Returns an always-true predicate if the property path does not exist on <typeparamref name="T"/>
    /// or if the value cannot be parsed to the property's type.
    /// </summary>
    public static Expression<Func<T, bool>> BuildPredicate<T>(string propertyName, string value)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var memberInfo = FindPropertyPath(parameter, propertyName);
        if (memberInfo is null)
            return AlwaysTrue<T>();

        var (member, property) = memberInfo.Value;
        return BuildEqualityCore<T>(parameter, member, property.PropertyType, value);
    }

    /// <summary>
    /// Builds an exact-match predicate on the value the selector returns (a navigation, a subquery, a
    /// computed value). Same rules as <see cref="BuildPredicate{T}(string, string)"/>: case-insensitive for
    /// strings, parsed for other types, always-true when the value cannot be parsed.
    /// </summary>
    /// <param name="selector">A lambda over <typeparamref name="T"/>, for example <c>x =&gt; x.User.Email</c>.</param>
    /// <param name="value">The value to match.</param>
    public static Expression<Func<T, bool>> BuildPredicate<T>(LambdaExpression selector, string value)
    {
        var parameter = SelectorParameter<T>(selector);
        return BuildEqualityCore<T>(parameter, selector.Body, selector.ReturnType, value);
    }

    private static Expression<Func<T, bool>> BuildEqualityCore<T>(
        ParameterExpression parameter, Expression member, Type valueType, string value)
    {
        var underlyingType = Nullable.GetUnderlyingType(valueType) ?? valueType;

        Expression body;
        if (IsEmptyValue(value))
        {
            body = BuildIsEmpty(member, valueType, underlyingType);
        }
        else if (underlyingType == typeof(string))
        {
            body = BuildNullSafeStringOperation(member, value, StringOperation.Equals);
        }
        else
        {
            var typedValue = ConvertTo(value, underlyingType);
            if (typedValue is null)
                return AlwaysTrue<T>();

            body = BuildNullableEqualityCheck(member, valueType, underlyingType, typedValue);
        }

        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    #endregion

    #region String Matching (Contains, StartsWith, EndsWith)

    /// <summary>
    /// Builds a substring-match (contains) predicate for the specified string property.
    /// Uses case-insensitive comparison. Null property values are treated as non-matching.
    /// Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist or is not a string.
    /// </summary>
    public static Expression<Func<T, bool>> BuildContainsPredicate<T>(string propertyName, string value)
    {
        return BuildStringOperationPredicate<T>(propertyName, value, StringOperation.Contains);
    }

    /// <summary>
    /// Builds a starts-with predicate for the specified string property.
    /// Uses case-insensitive comparison. Null property values are treated as non-matching.
    /// Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist or is not a string.
    /// </summary>
    public static Expression<Func<T, bool>> BuildStartsWithPredicate<T>(string propertyName, string value)
    {
        return BuildStringOperationPredicate<T>(propertyName, value, StringOperation.StartsWith);
    }

    /// <summary>
    /// Builds an ends-with predicate for the specified string property.
    /// Uses case-insensitive comparison. Null property values are treated as non-matching.
    /// Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist or is not a string.
    /// </summary>
    public static Expression<Func<T, bool>> BuildEndsWithPredicate<T>(string propertyName, string value)
    {
        return BuildStringOperationPredicate<T>(propertyName, value, StringOperation.EndsWith);
    }

    /// <summary>Substring match on the selector's string value (case-insensitive, null never matches).</summary>
    public static Expression<Func<T, bool>> BuildContainsPredicate<T>(LambdaExpression selector, string value)
        => BuildStringOperationPredicate<T>(selector, value, StringOperation.Contains);

    /// <summary>Prefix match on the selector's string value (case-insensitive, null never matches).</summary>
    public static Expression<Func<T, bool>> BuildStartsWithPredicate<T>(LambdaExpression selector, string value)
        => BuildStringOperationPredicate<T>(selector, value, StringOperation.StartsWith);

    /// <summary>Suffix match on the selector's string value (case-insensitive, null never matches).</summary>
    public static Expression<Func<T, bool>> BuildEndsWithPredicate<T>(LambdaExpression selector, string value)
        => BuildStringOperationPredicate<T>(selector, value, StringOperation.EndsWith);

    #endregion

    #region Multi-Value (IN Clause)

    /// <summary>
    /// Builds a multi-value (IN clause) predicate for the specified property.
    /// Generates an expression equivalent to SQL: WHERE Property IN (value1, value2, ...).
    /// Parses each string value to the property's type. Handles nullable properties.
    /// String comparisons are case-insensitive. Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist or no values can be parsed.
    /// </summary>
    public static Expression<Func<T, bool>> BuildMultiValuePredicate<T>(string propertyName, List<string> values)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var memberInfo = FindPropertyPath(parameter, propertyName);
        if (memberInfo is null || values.Count == 0)
            return AlwaysTrue<T>();

        var (member, property) = memberInfo.Value;
        return BuildMultiValueCore<T>(parameter, member, property.PropertyType, values);
    }

    /// <summary>
    /// IN-clause predicate on the selector's value. Same rules as
    /// <see cref="BuildMultiValuePredicate{T}(string, List{string})"/>.
    /// </summary>
    public static Expression<Func<T, bool>> BuildMultiValuePredicate<T>(LambdaExpression selector, List<string> values)
    {
        var parameter = SelectorParameter<T>(selector);
        if (values.Count == 0)
            return AlwaysTrue<T>();

        return BuildMultiValueCore<T>(parameter, selector.Body, selector.ReturnType, values);
    }

    private static Expression<Func<T, bool>> BuildMultiValueCore<T>(
        ParameterExpression parameter, Expression member, Type valueType, List<string> values)
    {
        var underlyingType = Nullable.GetUnderlyingType(valueType) ?? valueType;

        // GU-92B: an empty value is "no value", OR-ed with the others
        var anyEmpty = values.Any(IsEmptyValue);
        var rest = values.Where(v => !IsEmptyValue(v)).ToList();

        var body = rest.Count == 0
            ? null
            : underlyingType == typeof(string)
                ? BuildStringMultiValueBody(member, rest)
                : BuildTypedMultiValueBody(member, valueType, underlyingType, rest);

        if (anyEmpty)
        {
            var isEmpty = BuildIsEmpty(member, valueType, underlyingType);
            body = body is null ? isEmpty : Expression.OrElse(isEmpty, body);
        }

        return body is null ? AlwaysTrue<T>() : Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    /// <summary>A filter value that means "no value": null, empty or whitespace.</summary>
    private static bool IsEmptyValue(string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>
    /// The member has no value: null (a nullable value type or a reference), or for a string null or empty.
    /// A non-nullable value type always has one, so the check is false.
    /// </summary>
    private static Expression BuildIsEmpty(Expression member, Type valueType, Type underlyingType)
    {
        if (underlyingType == typeof(string))
        {
            return Expression.OrElse(
                Expression.Equal(member, Expression.Constant(null, typeof(string))),
                Expression.Equal(member, Expression.Constant(string.Empty, typeof(string))));
        }

        if (valueType != underlyingType)
        {
            return Expression.Not(Expression.Property(member, "HasValue"));
        }

        return valueType.IsValueType
            ? Expression.Constant(false)
            : Expression.Equal(member, Expression.Constant(null, valueType));
    }

    #endregion

    #region Range

    /// <summary>
    /// Builds a range predicate (>= min AND/OR &lt;= max) for the specified property.
    /// Supports numeric types (int, long, short, byte, float, double, decimal),
    /// DateTime, DateTimeOffset, DateOnly, TimeOnly, and TimeSpan. Handles nullable properties.
    /// Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist, is not a comparable type,
    /// or if values are unparseable.
    /// </summary>
    public static Expression<Func<T, bool>> BuildRangePredicate<T>(
        string propertyName, string? minValue, string? maxValue)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var memberInfo = FindPropertyPath(parameter, propertyName);
        if (memberInfo is null)
            return AlwaysTrue<T>();

        var (member, property) = memberInfo.Value;
        return BuildRangeCore<T>(parameter, member, property.PropertyType, minValue, maxValue);
    }

    /// <summary>
    /// Range predicate on the selector's value. Same rules as
    /// <see cref="BuildRangePredicate{T}(string, string?, string?)"/>.
    /// </summary>
    public static Expression<Func<T, bool>> BuildRangePredicate<T>(
        LambdaExpression selector, string? minValue, string? maxValue)
    {
        var parameter = SelectorParameter<T>(selector);
        return BuildRangeCore<T>(parameter, selector.Body, selector.ReturnType, minValue, maxValue);
    }

    private static Expression<Func<T, bool>> BuildRangeCore<T>(
        ParameterExpression parameter, Expression member, Type valueType, string? minValue, string? maxValue)
    {
        var underlyingType = Nullable.GetUnderlyingType(valueType) ?? valueType;

        if (!ComparableTypes.Contains(underlyingType))
            return AlwaysTrue<T>();

        var isNullable = valueType != underlyingType;

        Expression compareTarget = isNullable
            ? Expression.Property(member, "Value")
            : member;

        Expression? rangeBody = null;

        if (!string.IsNullOrWhiteSpace(minValue))
        {
            var min = ConvertTo(minValue, underlyingType);
            if (min is not null)
            {
                var minConstant = Expression.Constant(min, underlyingType);
                rangeBody = Expression.GreaterThanOrEqual(compareTarget, minConstant);
            }
        }

        if (!string.IsNullOrWhiteSpace(maxValue))
        {
            var max = ConvertTo(maxValue, underlyingType);
            if (max is not null)
            {
                var maxConstant = Expression.Constant(max, underlyingType);
                var maxExpr = Expression.LessThanOrEqual(compareTarget, maxConstant);
                rangeBody = rangeBody is null ? maxExpr : Expression.AndAlso(rangeBody, maxExpr);
            }
        }

        if (rangeBody is null)
            return AlwaysTrue<T>();

        if (isNullable)
        {
            var hasValue = Expression.Property(member, "HasValue");
            rangeBody = Expression.AndAlso(hasValue, rangeBody);
        }

        return Expression.Lambda<Func<T, bool>>(rangeBody, parameter);
    }

    /// <summary>
    /// Builds a date range predicate for the specified DateTime, DateTimeOffset, or DateOnly property.
    /// Parses date strings using invariant culture and applies >= min AND/OR &lt;= max comparisons.
    /// Supports nested properties via dot notation.
    /// Returns an always-true predicate if the property does not exist,
    /// is not a date type, or if date strings are unparseable.
    /// </summary>
    public static Expression<Func<T, bool>> BuildDateRangePredicate<T>(
        string propertyName, string? minDate, string? maxDate)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var memberInfo = FindPropertyPath(parameter, propertyName);
        if (memberInfo is null)
            return AlwaysTrue<T>();

        var (_, property) = memberInfo.Value;
        var underlyingType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        if (underlyingType != typeof(DateTime) && underlyingType != typeof(DateTimeOffset) && underlyingType != typeof(DateOnly))
            return AlwaysTrue<T>();

        string? validMin = null;
        string? validMax = null;

        if (!string.IsNullOrWhiteSpace(minDate) && TryParseDate(minDate, underlyingType))
            validMin = minDate;
        if (!string.IsNullOrWhiteSpace(maxDate) && TryParseDate(maxDate, underlyingType))
            validMax = maxDate;

        if (validMin is null && validMax is null)
            return AlwaysTrue<T>();

        return BuildRangePredicate<T>(propertyName, validMin, validMax);
    }

    #endregion

    #region Search (Free-Text Across String Properties)

    /// <summary>
    /// Builds a free-text search predicate that matches the search term against all string
    /// properties on <typeparamref name="T"/> using case-insensitive substring matching.
    /// Generates: x.Prop1.ToLower().Contains(term) || x.Prop2.ToLower().Contains(term) || ...
    /// Only searches top-level string properties (not nested navigation properties).
    /// Returns an always-true predicate if the search term is null/empty or the type has no string properties.
    /// </summary>
    public static Expression<Func<T, bool>> BuildSearchPredicate<T>(string? searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return AlwaysTrue<T>();

        var stringProperties = typeof(T).GetProperties()
            .Where(p => p.PropertyType == typeof(string) && p.CanRead)
            .ToList();

        if (stringProperties.Count == 0)
            return AlwaysTrue<T>();

        var parameter = Expression.Parameter(typeof(T), "x");
        Expression? combinedBody = null;

        foreach (var prop in stringProperties)
        {
            var member = Expression.Property(parameter, prop);
            var containsExpr = BuildNullSafeStringOperation(member, searchTerm, StringOperation.Contains);

            combinedBody = combinedBody is null
                ? containsExpr
                : Expression.OrElse(combinedBody, containsExpr);
        }

        return Expression.Lambda<Func<T, bool>>(combinedBody!, parameter);
    }

    #endregion

    #region Sorting

    /// <summary>
    /// Applies dynamic sorting to the queryable based on a sort expression.
    /// Supports single and multi-column sorting, and nested properties via dot notation.
    /// <para>
    /// Formats:
    /// <list type="bullet">
    /// <item>Single column: "PropertyName" (ascending) or "PropertyName desc" (descending)</item>
    /// <item>Multi-column: "PropertyName, OtherProperty desc" (comma-separated)</item>
    /// <item>Nested: "Customer.Name" or "Customer.Name desc"</item>
    /// </list>
    /// </para>
    /// Returns the queryable unchanged if no valid sort columns are found.
    /// </summary>
    public static IQueryable<T> ApplySorting<T>(IQueryable<T> query, string? sortExpression)
    {
        if (string.IsNullOrWhiteSpace(sortExpression))
            return query;

        var columns = sortExpression.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var isFirst = true;

        foreach (var column in columns)
        {
            var parts = column.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;

            var propertyPath = parts[0];
            var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);

            var parameter = Expression.Parameter(typeof(T), "x");
            var memberInfo = FindPropertyPath(parameter, propertyPath);
            if (memberInfo is null)
                continue;

            var (member, _) = memberInfo.Value;
            query = ApplyOrder(query, Expression.Lambda(member, parameter), descending, thenBy: !isFirst);
            isFirst = false;
        }

        return query;
    }

    /// <summary>
    /// Adds one sort key: <c>OrderBy</c>/<c>OrderByDescending</c>, or <c>ThenBy</c>/<c>ThenByDescending</c>
    /// when <paramref name="thenBy"/> is true (the query must already be ordered).
    /// </summary>
    /// <param name="query">The query to order.</param>
    /// <param name="selector">A lambda over <typeparamref name="T"/> returning the sort key.</param>
    /// <param name="descending">Whether to sort descending.</param>
    /// <param name="thenBy">Whether this key follows an earlier one.</param>
    public static IQueryable<T> ApplyOrder<T>(IQueryable<T> query, LambdaExpression selector, bool descending, bool thenBy)
    {
        SelectorParameter<T>(selector);

        var methodName = (thenBy, descending) switch
        {
            (false, false) => nameof(Queryable.OrderBy),
            (false, true) => nameof(Queryable.OrderByDescending),
            (true, false) => nameof(Queryable.ThenBy),
            (true, true) => nameof(Queryable.ThenByDescending)
        };

        var call = Expression.Call(
            typeof(Queryable),
            methodName,
            new[] { typeof(T), selector.ReturnType },
            query.Expression,
            Expression.Quote(selector));

        return query.Provider.CreateQuery<T>(call);
    }

    #endregion

    #region Private Helpers

    private enum StringOperation
    {
        Equals,
        Contains,
        StartsWith,
        EndsWith
    }

    /// <summary>
    /// Resolves a property path (supports dot notation for nested properties).
    /// Returns the final MemberExpression and PropertyInfo, or null if any segment is invalid.
    /// <para>
    /// Examples:
    /// <list type="bullet">
    /// <item>"Name" → x.Name</item>
    /// <item>"Customer.Name" → x.Customer.Name</item>
    /// <item>"Order.Customer.Email" → x.Order.Customer.Email</item>
    /// </list>
    /// </para>
    /// </summary>
    private static (Expression Member, PropertyInfo Property)? FindPropertyPath(
        Expression root, string propertyPath)
    {
        var segments = propertyPath.Split('.');
        Expression current = root;
        PropertyInfo? property = null;
        var currentType = root.Type;

        foreach (var segment in segments)
        {
            property = currentType.GetProperties()
                .FirstOrDefault(p => string.Equals(p.Name, segment, StringComparison.OrdinalIgnoreCase));

            if (property is null)
                return null;

            current = Expression.Property(current, property);
            currentType = property.PropertyType;

            // For nullable types, we need the underlying type for further navigation
            var underlying = Nullable.GetUnderlyingType(currentType);
            if (underlying is not null && segments.Length > 1)
                currentType = underlying;
        }

        return property is null ? null : (current, property);
    }

    private static Expression<Func<T, bool>> AlwaysTrue<T>()
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        return Expression.Lambda<Func<T, bool>>(Expression.Constant(true), parameter);
    }

    /// <summary>
    /// Builds a null-safe string operation expression:
    /// x.Property != null &amp;&amp; x.Property.ToLower().{Operation}(value.ToLower())
    /// </summary>
    private static Expression BuildNullSafeStringOperation(
        Expression member, string value, StringOperation operation)
    {
        var toLowerMethod = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
        var nullCheck = Expression.NotEqual(member, Expression.Constant(null, typeof(string)));
        var memberLower = Expression.Call(member, toLowerMethod);
        var valueLower = Expression.Constant(value.ToLower(CultureInfo.InvariantCulture), typeof(string));

        Expression operationExpr = operation switch
        {
            StringOperation.Equals => Expression.Equal(memberLower, valueLower),
            StringOperation.Contains => Expression.Call(memberLower,
                typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!, valueLower),
            StringOperation.StartsWith => Expression.Call(memberLower,
                typeof(string).GetMethod(nameof(string.StartsWith), new[] { typeof(string) })!, valueLower),
            StringOperation.EndsWith => Expression.Call(memberLower,
                typeof(string).GetMethod(nameof(string.EndsWith), new[] { typeof(string) })!, valueLower),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        return Expression.AndAlso(nullCheck, operationExpr);
    }

    /// <summary>
    /// Builds a string operation predicate with property validation.
    /// </summary>
    private static Expression<Func<T, bool>> BuildStringOperationPredicate<T>(
        string propertyName, string value, StringOperation operation)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var memberInfo = FindPropertyPath(parameter, propertyName);
        if (memberInfo is null)
            return AlwaysTrue<T>();

        var (member, property) = memberInfo.Value;
        if (property.PropertyType != typeof(string) || IsEmptyValue(value))
            return AlwaysTrue<T>();

        var body = BuildNullSafeStringOperation(member, value, operation);
        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    /// <summary>
    /// Builds a string operation predicate on a selector; always-true when the selector is not a string.
    /// </summary>
    private static Expression<Func<T, bool>> BuildStringOperationPredicate<T>(
        LambdaExpression selector, string value, StringOperation operation)
    {
        var parameter = SelectorParameter<T>(selector);
        if (selector.ReturnType != typeof(string) || IsEmptyValue(value))
            return AlwaysTrue<T>();

        var body = BuildNullSafeStringOperation(selector.Body, value, operation);
        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    /// <summary>
    /// The selector's parameter, after checking it is a one-parameter lambda over <typeparamref name="T"/>.
    /// A wrong selector is a programming error, so it throws.
    /// </summary>
    private static ParameterExpression SelectorParameter<T>(LambdaExpression selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (selector.Parameters.Count != 1 || selector.Parameters[0].Type != typeof(T))
        {
            throw new ArgumentException(
                $"The selector must be a lambda with one parameter of type {typeof(T).Name}.", nameof(selector));
        }

        return selector.Parameters[0];
    }

    /// <summary>
    /// Builds an equality check that handles nullable types correctly.
    /// For nullable: x.Property.HasValue &amp;&amp; x.Property.Value == typedValue
    /// For non-nullable: x.Property == typedValue
    /// </summary>
    private static Expression BuildNullableEqualityCheck(
        Expression member, Type propertyType, Type underlyingType, object typedValue)
    {
        var isNullable = propertyType != underlyingType;
        var constant = Expression.Constant(typedValue, underlyingType);

        if (isNullable)
        {
            var hasValue = Expression.Property(member, "HasValue");
            var memberValue = Expression.Property(member, "Value");
            var equals = Expression.Equal(memberValue, constant);
            return Expression.AndAlso(hasValue, equals);
        }

        return Expression.Equal(member, constant);
    }

    /// <summary>
    /// A case-insensitive string multi-value check:
    /// x.Property != null &amp;&amp; lowerValues.Contains(x.Property.ToLower())
    /// </summary>
    private static Expression BuildStringMultiValueBody(Expression member, List<string> values)
    {
        var lowerValues = values.Select(v => v.ToLower(CultureInfo.InvariantCulture)).ToList();
        var toLowerMethod = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
        var containsMethod = typeof(Enumerable).GetMethods()
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(string));

        var nullCheck = Expression.NotEqual(member, Expression.Constant(null, typeof(string)));
        var memberLower = Expression.Call(member, toLowerMethod);
        var valuesConstant = Expression.Constant(lowerValues, typeof(List<string>));
        var contains = Expression.Call(containsMethod, valuesConstant, memberLower);
        return Expression.AndAlso(nullCheck, contains);
    }

    /// <summary>
    /// A typed multi-value check for non-string properties: parses the values, builds a typed list, and
    /// uses Enumerable.Contains. Null when no value parses (the caller then ignores the filter).
    /// </summary>
    private static Expression? BuildTypedMultiValueBody(
        Expression member, Type propertyType, Type underlyingType, List<string> values)
    {
        var parsedValues = values
            .Select(v => ConvertTo(v, underlyingType))
            .Where(v => v is not null)
            .ToList();

        if (parsedValues.Count == 0)
            return null;

        var listType = typeof(List<>).MakeGenericType(underlyingType);
        var typedList = Activator.CreateInstance(listType)!;
        var addMethod = listType.GetMethod("Add")!;
        foreach (var val in parsedValues)
            addMethod.Invoke(typedList, new[] { val });

        var containsMethod = typeof(Enumerable).GetMethods()
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(underlyingType);

        var valuesConstant = Expression.Constant(typedList);
        var isNullable = propertyType != underlyingType;

        if (isNullable)
        {
            var hasValue = Expression.Property(member, "HasValue");
            var memberValue = Expression.Property(member, "Value");
            var contains = Expression.Call(containsMethod, valuesConstant, memberValue);
            return Expression.AndAlso(hasValue, contains);
        }

        return Expression.Call(containsMethod, valuesConstant, member);
    }

    /// <summary>
    /// Validates that a date string can be parsed for the given date type.
    /// </summary>
    private static bool TryParseDate(string value, Type dateType)
    {
        if (dateType == typeof(DateTime))
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        if (dateType == typeof(DateTimeOffset))
            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        if (dateType == typeof(DateOnly))
            return DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        return false;
    }

    /// <summary>
    /// Converts a string value to the specified target type using invariant culture.
    /// Returns null if conversion fails (safe degradation).
    /// </summary>
    private static object? ConvertTo(string value, Type targetType)
    {
        try
        {
            if (targetType == typeof(string)) return value;
            if (targetType == typeof(Guid)) return Guid.Parse(value);
            if (targetType == typeof(DateTime)) return DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            if (targetType == typeof(DateTimeOffset)) return DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
            if (targetType == typeof(DateOnly)) return DateOnly.Parse(value, CultureInfo.InvariantCulture);
            if (targetType == typeof(TimeOnly)) return TimeOnly.Parse(value, CultureInfo.InvariantCulture);
            if (targetType == typeof(TimeSpan)) return TimeSpan.Parse(value, CultureInfo.InvariantCulture);
            if (targetType == typeof(bool)) return ParseBoolean(value);
            if (targetType.IsEnum) return Enum.Parse(targetType, value, ignoreCase: true);
            return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Parses boolean values robustly, accepting common representations.
    /// </summary>
    private static bool? ParseBoolean(string value)
    {
        return value.ToLower(CultureInfo.InvariantCulture) switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => null
        };
    }

    #endregion
}
