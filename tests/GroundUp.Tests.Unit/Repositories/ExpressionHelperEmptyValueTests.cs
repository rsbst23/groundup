using System.Linq.Expressions;
using GroundUp.Repositories;
using GroundUp.Tests.Unit.Repositories.TestHelpers;

namespace GroundUp.Tests.Unit.Repositories;

/// <summary>
/// GU-92B Requirement 1: an empty value (null, empty or whitespace) in an exact or multi-value filter means
/// "no value". Each case runs through a property path and through a selector, the two ways a list names
/// a field.
/// </summary>
public sealed class ExpressionHelperEmptyValueTests
{
    private static readonly Guid Category = Guid.NewGuid();

    private static readonly TestEntity NoCategory = new() { Name = "no-category", Score = 1, CategoryId = null, Description = null };
    private static readonly TestEntity WithCategory = new() { Name = "with-category", Score = 2, CategoryId = Category, Description = "" };
    private static readonly TestEntity OtherCategory = new() { Name = "other", Score = 3, CategoryId = Guid.NewGuid(), Description = "Text" };
    private static readonly TestEntity[] All = [NoCategory, WithCategory, OtherCategory];

    private static readonly Expression<Func<TestEntity, Guid?>> CategorySelector = x => x.CategoryId;
    private static readonly Expression<Func<TestEntity, string?>> DescriptionSelector = x => x.Description;
    private static readonly Expression<Func<TestEntity, int>> ScoreSelector = x => x.Score;

    private static List<string> Names(Expression<Func<TestEntity, bool>> predicate)
        => All.AsQueryable().Where(predicate).Select(x => x.Name).OrderBy(n => n).ToList();

    public static TheoryData<string?> EmptyValues => new() { null, "", "  " };

    [Theory]
    [MemberData(nameof(EmptyValues))]
    public void BuildMultiValuePredicate_EmptyValueAlone_MatchesNull(string? empty)
    {
        var values = new List<string> { empty! };

        Assert.Equal(["no-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("CategoryId", values)));
        Assert.Equal(["no-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>(CategorySelector, values)));
    }

    [Fact]
    public void BuildMultiValuePredicate_EmptyValueAndAnId_MatchesEither()
    {
        var values = new List<string> { "", Category.ToString() };

        Assert.Equal(["no-category", "with-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("CategoryId", values)));
        Assert.Equal(["no-category", "with-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>(CategorySelector, values)));
    }

    [Fact]
    public void BuildMultiValuePredicate_EmptyValueAndAnUnparseableOne_MatchesNullOnly()
    {
        var values = new List<string> { "", "not-a-guid" };

        Assert.Equal(["no-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("CategoryId", values)));
    }

    [Fact]
    public void BuildMultiValuePredicate_OnlyUnparseableValues_IsIgnored()
    {
        Assert.Equal(3, Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("CategoryId", ["not-a-guid"])).Count);
    }

    [Fact]
    public void BuildMultiValuePredicate_StringEmptyValue_MatchesNullAndEmpty()
    {
        var values = new List<string> { "" };

        Assert.Equal(["no-category", "with-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("Description", values)));
        Assert.Equal(["no-category", "with-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>(DescriptionSelector, values)));
    }

    [Fact]
    public void BuildMultiValuePredicate_StringEmptyValueAndText_MatchesEither()
    {
        var values = new List<string> { "", "TEXT" };

        Assert.Equal(["no-category", "other", "with-category"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("Description", values)));
    }

    [Fact]
    public void BuildMultiValuePredicate_NonNullableEmptyValue_MatchesNothing()
    {
        Assert.Empty(Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("Score", [""])));
        Assert.Empty(Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>(ScoreSelector, [""])));
    }

    [Fact]
    public void BuildMultiValuePredicate_NonNullableEmptyValueAndANumber_MatchesTheNumber()
    {
        Assert.Equal(["other"], Names(ExpressionHelper.BuildMultiValuePredicate<TestEntity>("Score", ["", "3"])));
    }

    [Theory]
    [MemberData(nameof(EmptyValues))]
    public void BuildPredicate_EmptyValue_MatchesNull(string? empty)
    {
        Assert.Equal(["no-category"], Names(ExpressionHelper.BuildPredicate<TestEntity>("CategoryId", empty!)));
        Assert.Equal(["no-category"], Names(ExpressionHelper.BuildPredicate<TestEntity>(CategorySelector, empty!)));
    }

    [Fact]
    public void BuildPredicate_StringEmptyValue_MatchesNullAndEmpty()
    {
        Assert.Equal(["no-category", "with-category"], Names(ExpressionHelper.BuildPredicate<TestEntity>("Description", "")));
    }

    [Fact]
    public void BuildPredicate_NonNullableEmptyValue_MatchesNothing()
    {
        Assert.Empty(Names(ExpressionHelper.BuildPredicate<TestEntity>("Score", "")));
    }

    [Theory]
    [MemberData(nameof(EmptyValues))]
    public void SubstringPredicates_EmptyValue_AreIgnored(string? empty)
    {
        Assert.Equal(3, Names(ExpressionHelper.BuildContainsPredicate<TestEntity>("Description", empty!)).Count);
        Assert.Equal(3, Names(ExpressionHelper.BuildStartsWithPredicate<TestEntity>("Description", empty!)).Count);
        Assert.Equal(3, Names(ExpressionHelper.BuildEndsWithPredicate<TestEntity>(DescriptionSelector, empty!)).Count);
    }

    [Fact]
    public void BuildRangePredicate_EmptyValues_AreIgnored()
    {
        Assert.Equal(3, Names(ExpressionHelper.BuildRangePredicate<TestEntity>("Score", "", " ")).Count);
    }
}
