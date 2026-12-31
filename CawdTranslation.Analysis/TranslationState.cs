namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Globalization;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// The state of the translation of the body being written, shared by the code that writes it and the code that analyzes it.
/// </summary>
internal sealed class TranslationState
{
    /// <summary>
    /// Gets or sets the context of the body being written, or <see langword="null"/> outside a body.
    /// </summary>
    public BodyContext? CurrentBody { get; set; }

    /// <summary>
    /// Gets or sets the number of nested Dafny lambdas being written, out of which nothing can be hoisted.
    /// </summary>
    public int PureLambdaDepth { get; set; }

    /// <summary>
    /// Gets a value indicating whether statements can be written before the expression being written: it is in a body, outside a Dafny lambda.
    /// </summary>
    public bool IsHoistingPossible
        => CurrentBody is not null && PureLambdaDepth == 0;

    /// <summary>
    /// Gets or sets a value indicating whether the body of a function is being written, where a throw expression of an argument exception is written as an assertion.
    /// </summary>
    public bool IsInFunction { get; set; }

    /// <summary>
    /// Gets or sets the number of bound variables of LINQ translations created so far in the function being written.
    /// </summary>
    public int FunctionBoundCount { get; set; }

    /// <summary>
    /// Gets or sets the value that replaces <see langword="this"/> in the expression being written, or <see langword="null"/> to write it as in the members of its type.
    /// </summary>
    public string? ThisReplacement { get; set; }

    /// <summary>
    /// Gets the translated values that replace parameters in the expression being written, such as the value parameter of a normalizing init accessor.
    /// </summary>
    public Dictionary<IParameterSymbol, DafnyWriter> ParameterSubstitutionTable { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the translated values that replace local variables in the expression being written, such as the return value in a condition.
    /// </summary>
    public Dictionary<ILocalSymbol, string> LocalSubstitutionTable { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the translations of the position reads of the loop invariant being written, by their syntax (see the Loop Invariants section of the specification).
    /// </summary>
    public Dictionary<SyntaxNode, string> LoopPositionTable { get; } = [];

    /// <summary>
    /// Gets or sets the condition of the loop invariant or of the assertion being written, or <see langword="null"/> if there is none. The condition is evaluated
    /// where it is written, so that a lambda in it can read a local variable that is assigned.
    /// </summary>
    public SyntaxNode? InPlaceCondition { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the condition being written is that of a clause of a method or a constructor, evaluated on entry or at exit, where
    /// the invariants over mutable state hold.
    /// </summary>
    public bool IsInMethodClause { get; set; }

    /// <summary>
    /// Gets or sets the condition of a contract being translated, or <see langword="null"/> outside such a condition.
    /// </summary>
    public ContractCondition? CurrentCondition { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the axioms of the invariants over mutable state are applied to <c>this</c> in the expression being written, such as
    /// the condition of a loop, rather than with statements before it.
    /// </summary>
    public bool IsAppliedToThis { get; set; }

    /// <summary>
    /// Creates the name of a new bound variable of a LINQ translation, <c>i_</c> followed by its number in the body or the function being written.
    /// </summary>
    /// <returns>The name.</returns>
    public string CreateBoundVariable()
        => CurrentBody is BodyContext Context ? Context.CreateBoundVariable() : $"i_{(++FunctionBoundCount).ToString(CultureInfo.InvariantCulture)}";
}
