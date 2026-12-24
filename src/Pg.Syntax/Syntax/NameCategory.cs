namespace Pg.Syntax.Syntax;

/// <summary>
/// Which words a place for a name accepts: the name nonterminals of gram.y. Whether a certain name needs quotes there says
/// <see cref="SyntaxFacts.NeedsQuotes"/>.
/// </summary>
public enum NameCategory : byte
{
    /// <summary>The token is no name.</summary>
    None,

    /// <summary>gram.y: ColId. An identifier, an unreserved keyword or a column-name keyword.</summary>
    ColId,

    /// <summary>gram.y: type_function_name. An identifier, an unreserved keyword or a type-or-function-name keyword.</summary>
    TypeFunctionName,

    /// <summary>gram.y: NonReservedWord. An identifier or any keyword that is not reserved.</summary>
    NonReservedWord,

    /// <summary>gram.y: ColLabel. An identifier or any keyword.</summary>
    ColLabel,

    /// <summary>gram.y: BareColLabel. An identifier, or a keyword that can be a label without AS.</summary>
    BareColLabel,

    /// <summary>gram.y: RoleSpec. A NonReservedWord, where <c>public</c> and <c>none</c> have a meaning of their own.</summary>
    RoleSpec,
}
