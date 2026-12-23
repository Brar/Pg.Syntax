using Pg.Syntax.Syntax;

namespace Pg.Syntax.Tests.Syntax;

/// <summary>What some nodes say beyond their parts, and which node stands for what where two rules look alike.</summary>
public class NodeModelTests
{
    [Theory]
    [InlineData("SELECT x = ANY (SELECT 1)", "SELECT QuantifiedSubqueryComparisonExpression[ x = ANY ParenthesizedQuery[ ( SelectQuery[ SELECT 1 ] ) ] ]")]
    [InlineData("SELECT x = ANY ((SELECT 1))", "SELECT QuantifiedSubqueryComparisonExpression[ x = ANY ParenthesizedQuery[ ( ParenthesizedQuery[ ( SelectQuery[ SELECT 1 ] ) ] ) ] ]")]
    [InlineData("SELECT x NOT LIKE ALL (VALUES (1))", "SELECT QuantifiedSubqueryComparisonExpression[ x NOT LIKE ALL ParenthesizedQuery[ ( ValuesQuery[ VALUES ValuesRow[ ( 1 ) ] ] ) ] ]")]
    [InlineData("SELECT x = SOME (y)", "SELECT QuantifiedComparisonExpression[ x = SOME ( y ) ]")]
    [InlineData("SELECT x = ALL ((y))", "SELECT QuantifiedComparisonExpression[ x = ALL ( ParenthesizedExpression[ ( y ) ] ) ]")]
    [InlineData("SELECT x = ANY ((SELECT 1) + 1)", "SELECT QuantifiedComparisonExpression[ x = ANY ( BinaryExpression[ ParenthesizedQuery[ ( SelectQuery[ SELECT 1 ] ) ] + 1 ] ) ]")]
    [InlineData("SELECT x = ANY", "SELECT QuantifiedComparisonExpression[ x = ANY ~OpenParenToken ~Expression ~CloseParenToken ]")]
    [InlineData("SELECT x = ANY (y", "SELECT QuantifiedComparisonExpression[ x = ANY ( y ~CloseParenToken ]")]
    [InlineData("SELECT x = ANY ()", "SELECT QuantifiedComparisonExpression[ x = ANY ( ~Expression ) ]")]
    public void Any_and_all_take_a_query_or_an_array_in_parentheses(string text, string expected)
    {
        SyntaxTree tree = SyntaxTree.Parse(text);

        Assert.Null(TreeValidator.Check(tree, text));
        Assert.Equal($"SelectQuery[ {expected} ]", TreeText.Statements(tree));
    }

    [Fact]
    public void A_scalar_subquery_is_a_query_as_a_value()
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT x = ANY (SELECT 1), x IN (SELECT 2), (SELECT 3), (SELECT 4).a, EXISTS (SELECT 5), ARRAY(SELECT 6)");

        Assert.False(tree.HasErrors);
        Assert.Equal(["(SELECT 3)", "(SELECT 4)"], tree.Root.DescendantNodes().OfType<ScalarSubqueryExpressionSyntax>().Select(static node => node.ToString()));
    }

    [Theory]
    [InlineData("PATH 'b'", XmlTableColumnOptionKind.Path)]
    [InlineData("\"path\" 'b'", XmlTableColumnOptionKind.Path)]
    [InlineData("U&\"\\0070ath\" 'b'", XmlTableColumnOptionKind.Path)]
    [InlineData("DEFAULT 5", XmlTableColumnOptionKind.Default)]
    [InlineData("\"default\" 5", XmlTableColumnOptionKind.Default)]
    [InlineData("NULL", XmlTableColumnOptionKind.Null)]
    [InlineData("NOT NULL", XmlTableColumnOptionKind.NotNull)]
    [InlineData("\"PATH\" 'b'", XmlTableColumnOptionKind.Unknown)]
    [InlineData("foo 'b'", XmlTableColumnOptionKind.Unknown)]
    [InlineData("__pg__is_not_null true", XmlTableColumnOptionKind.Unknown)]
    public void The_option_of_an_xmltable_column_is_what_its_value_says(string option, XmlTableColumnOptionKind expected)
    {
        SyntaxTree tree = SyntaxTree.Parse($"SELECT 1 FROM XMLTABLE('/a' PASSING b COLUMNS c int {option})");

        // PostgreSQL refuses exactly what is unknown.
        Assert.Equal(expected == XmlTableColumnOptionKind.Unknown, tree.HasErrors);
        XmlTableColumnOptionSyntax node = Assert.Single(tree.Root.DescendantNodes().OfType<XmlTableColumnOptionSyntax>());
        Assert.Equal(option, node.ToString());
        Assert.Equal(expected, node.OptionKind);
    }

    [Theory]
    [InlineData("json_object(a)", true)]
    [InlineData("JSON_OBJECT(a, b)", true)]
    [InlineData("\"json_object\"(a)", false)]
    [InlineData("json_object.f(a)", false)]
    [InlineData("pg_catalog.json_object(a)", false)]
    [InlineData("overlay(a, b)", false)]
    [InlineData("substring(a, b)", false)]
    [InlineData("f(a)", false)]
    public void Only_json_object_is_called_in_pg_catalog(string call, bool expected)
    {
        SyntaxTree tree = SyntaxTree.Parse("SELECT " + call);

        Assert.False(tree.HasErrors);
        Assert.Equal(expected, Assert.Single(tree.Root.DescendantNodes().OfType<FunctionCallExpressionSyntax>()).IsSystemFunction);
    }

    /// <summary>What the summary of <see cref="FunctionCallExpressionSyntax.IsSystemFunction"/> says of such a call.</summary>
    [Theory]
    [InlineData("json_object(ALL a)")]
    [InlineData("json_object(DISTINCT a)")]
    [InlineData("json_object(VARIADIC a)")]
    [InlineData("json_object(a ORDER BY a)")]
    [InlineData("json_object(a) WITHIN GROUP (ORDER BY a)")]
    [InlineData("json_object(a) FILTER (WHERE a)")]
    [InlineData("json_object(a) OVER ()")]
    public void A_call_of_json_object_has_plain_arguments_and_nothing_behind_them(string call)
    {
        Assert.Equal("SyntaxError", SyntaxTree.Parse("SELECT " + call).FirstError?.Id);
        Assert.False(SyntaxTree.Parse("SELECT " + call.Replace("json_object", "f", StringComparison.Ordinal)).HasErrors);
    }

    [Theory]
    [InlineData("1 FROM a WHERE b GROUP BY c HAVING d WINDOW w AS () ORDER BY e LIMIT 1 OFFSET 2 FOR UPDATE", true)]
    [InlineData("DISTINCT ON (a) a, b", true)]
    [InlineData("ALL a", true)]
    [InlineData("WITH a AS (SELECT 1) 1", false)]
    [InlineData("1 INTO a", false)]
    [InlineData("1 UNION SELECT 2", false)]
    [InlineData("1 INTERSECT SELECT 2", false)]
    [InlineData("1 EXCEPT SELECT 2", false)]
    public void An_expression_of_plpgsql_has_the_clauses_its_summary_names(string text, bool isAccepted) =>
        Assert.Equal(!isAccepted, SyntaxTree.Parse(text, SqlParseMode.PlpgsqlExpression).HasErrors);

    [Theory]
    [InlineData("SELECT 1 GROUP BY ALL")]                                     // needs an element
    [InlineData("SELECT x AND ANY (y)")]                                      // not a subquery_Op
    [InlineData("SELECT x OR ALL (y)")]
    [InlineData("SELECT INTERVAL '1' YEAR TO YEAR")]                          // no last field
    [InlineData("SELECT INTERVAL '1' HOUR TO DAY")]
    [InlineData("SELECT JSON_QUERY(a, '$' WITHOUT CONDITIONAL WRAPPER)")]     // only behind WITH
    public void What_the_declarations_exclude_is_a_syntax_error(string text) => Assert.Equal("SyntaxError", SyntaxTree.Parse(text).FirstError?.Id);
}
