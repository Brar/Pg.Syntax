namespace Pg.Syntax.Syntax;

// Windows (docs/grammar-spec/chunk-14.md).

/// <summary>gram.y: window_clause, window_definition_list. <c>WINDOW w AS (...), ...</c>.</summary>
[SyntaxNode]
public sealed partial class WindowClauseSyntax : SyntaxNode
{
    /// <summary>The <c>WINDOW</c>.</summary>
    public partial SyntaxToken WindowKeyword { get; }

    /// <summary>The definitions.</summary>
    public partial SeparatedSyntaxList<WindowDefinitionSyntax> Definitions { get; }
}

/// <summary>gram.y: window_definition. <c>name AS (...)</c>.</summary>
[SyntaxNode]
public sealed partial class WindowDefinitionSyntax : SyntaxNode
{
    /// <summary>The name.</summary>
    [NameSlot("ColId")]
    public partial SyntaxToken Name { get; }

    /// <summary>The <c>AS</c>.</summary>
    public partial SyntaxToken AsKeyword { get; }

    /// <summary>The specification.</summary>
    public partial WindowSpecificationSyntax Specification { get; }
}

/// <summary>gram.y: window_specification, opt_existing_window_name. <c>([window] [PARTITION BY ...] [ORDER BY ...] [frame])</c>.</summary>
[SyntaxNode]
public sealed partial class WindowSpecificationSyntax : SyntaxNode
{
    /// <summary>The <c>(</c>.</summary>
    public partial SyntaxToken OpenParenToken { get; }

    /// <summary>
    /// The window this one starts from, if there is one. The words partition, range, rows and groups are ColId, but
    /// without quotes they begin the clauses that follow.
    /// </summary>
    [NameSlot("ColId")]
    public partial SyntaxToken? ExistingWindow { get; }

    /// <summary>The PARTITION BY clause, if there is one.</summary>
    public partial WindowPartitionClauseSyntax? PartitionBy { get; }

    /// <summary>The ORDER BY clause, if there is one.</summary>
    public partial OrderByClauseSyntax? OrderBy { get; }

    /// <summary>The frame clause, if there is one.</summary>
    public partial WindowFrameClauseSyntax? Frame { get; }

    /// <summary>The <c>)</c>.</summary>
    public partial SyntaxToken CloseParenToken { get; }
}

/// <summary>gram.y: opt_partition_clause.</summary>
[SyntaxNode]
public sealed partial class WindowPartitionClauseSyntax : SyntaxNode
{
    /// <summary>The <c>PARTITION</c>.</summary>
    public partial SyntaxToken PartitionKeyword { get; }

    /// <summary>The <c>BY</c>.</summary>
    public partial SyntaxToken ByKeyword { get; }

    /// <summary>The expressions.</summary>
    public partial SeparatedSyntaxList<ExpressionSyntax> Expressions { get; }
}

/// <summary>gram.y: opt_frame_clause, frame_extent. <c>ROWS start</c> or <c>ROWS BETWEEN start AND end</c>.</summary>
[SyntaxNode]
public sealed partial class WindowFrameClauseSyntax : SyntaxNode
{
    /// <summary><c>RANGE</c>, <c>ROWS</c> or <c>GROUPS</c>.</summary>
    [TokenKinds("RangeKeyword", "RowsKeyword", "GroupsKeyword")]
    public partial SyntaxToken UnitKeyword { get; }

    /// <summary>The <c>BETWEEN</c>, if it is there.</summary>
    public partial SyntaxToken? BetweenKeyword { get; }

    /// <summary>The start.</summary>
    public partial FrameBoundSyntax Start { get; }

    /// <summary>The <c>AND</c>, if it is there.</summary>
    public partial SyntaxToken? AndKeyword { get; }

    /// <summary>The end, if there is one.</summary>
    public partial FrameBoundSyntax? End { get; }

    /// <summary>The EXCLUDE clause, if there is one.</summary>
    public partial FrameExclusionClauseSyntax? Exclusion { get; }
}

/// <summary>gram.y: frame_bound. Where a window frame begins or ends.</summary>
[SyntaxCategory]
public closed partial class FrameBoundSyntax : SyntaxNode;

/// <summary><c>UNBOUNDED PRECEDING | FOLLOWING</c></summary>
[SyntaxNode]
public sealed partial class UnboundedFrameBoundSyntax : FrameBoundSyntax
{
    /// <summary>The <c>UNBOUNDED</c>.</summary>
    public partial SyntaxToken UnboundedKeyword { get; }

    /// <summary><c>PRECEDING</c> or <c>FOLLOWING</c>.</summary>
    [TokenKinds("PrecedingKeyword", "FollowingKeyword")]
    public partial SyntaxToken DirectionKeyword { get; }
}

/// <summary><c>CURRENT ROW</c></summary>
[SyntaxNode]
public sealed partial class CurrentRowFrameBoundSyntax : FrameBoundSyntax
{
    /// <summary>The <c>CURRENT</c>.</summary>
    public partial SyntaxToken CurrentKeyword { get; }

    /// <summary>The <c>ROW</c>.</summary>
    public partial SyntaxToken RowKeyword { get; }
}

/// <summary><c>offset PRECEDING | FOLLOWING</c></summary>
[SyntaxNode]
public sealed partial class OffsetFrameBoundSyntax : FrameBoundSyntax
{
    /// <summary>The offset.</summary>
    public partial ExpressionSyntax Offset { get; }

    /// <summary><c>PRECEDING</c> or <c>FOLLOWING</c>.</summary>
    [TokenKinds("PrecedingKeyword", "FollowingKeyword")]
    public partial SyntaxToken DirectionKeyword { get; }
}

/// <summary>gram.y: opt_window_exclusion_clause. <c>EXCLUDE CURRENT ROW | GROUP | TIES | NO OTHERS</c>.</summary>
[SyntaxNode]
public sealed partial class FrameExclusionClauseSyntax : SyntaxNode
{
    /// <summary>The <c>EXCLUDE</c>.</summary>
    public partial SyntaxToken ExcludeKeyword { get; }

    /// <summary><c>CURRENT</c>, <c>GROUP</c>, <c>TIES</c> or <c>NO</c>.</summary>
    [TokenKinds("CurrentKeyword", "GroupKeyword", "TiesKeyword", "NoKeyword")]
    public partial SyntaxToken WhatKeyword { get; }

    /// <summary><c>ROW</c> or <c>OTHERS</c>, if it is there.</summary>
    [TokenKinds("RowKeyword", "OthersKeyword")]
    public partial SyntaxToken? RowOrOthersKeyword { get; }
}
