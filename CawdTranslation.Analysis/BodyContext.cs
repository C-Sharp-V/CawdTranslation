namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Globalization;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents the state of the translation of the body of a method, an accessor or a constructor body method: the writer of the body, how the method returns, the statements that enclose the statement being translated, and the numbering of temporary variables and labels.
/// </summary>
/// <param name="writer">The writer of the body.</param>
/// <param name="method">The method, the accessor or the constructor.</param>
/// <param name="isThrowing">Whether the method can throw.</param>
/// <param name="referenceParameters">The <see langword="out"/> and <see langword="ref"/> parameters of the method.</param>
internal sealed class BodyContext(DafnyWriter writer, IMethodSymbol method, bool isThrowing, List<IParameterSymbol> referenceParameters)
{
    /// <summary>
    /// Gets the writer of the body, where the statements of hoisted expressions are written before the statement that contains them.
    /// </summary>
    public DafnyWriter Writer { get; } = writer;

    /// <summary>
    /// Gets the method, the accessor or the constructor.
    /// </summary>
    public IMethodSymbol Method { get; } = method;

    /// <summary>
    /// Gets a value indicating whether the method can throw.
    /// </summary>
    public bool IsThrowing { get; } = isThrowing;

    /// <summary>
    /// Gets the <see langword="out"/> and <see langword="ref"/> parameters of the method.
    /// </summary>
    public List<IParameterSymbol> ReferenceParameters { get; } = referenceParameters;

    /// <summary>
    /// Gets the statements that enclose the statement being translated and that <see langword="break"/> or <see langword="continue"/> can apply to, the innermost on top.
    /// </summary>
    public Stack<JumpTarget> JumpTargetStack { get; } = new();

    /// <summary>
    /// Gets or sets the number of <see langword="do"/> statements translated so far in the body.
    /// </summary>
    public int DoCount { get; set; }

    /// <summary>
    /// Gets the regions of the <see langword="try"/> statements that enclose the statement being translated, the innermost on top.
    /// </summary>
    public Stack<TryRegion> TryRegionStack { get; } = new();

    /// <summary>
    /// Gets the local functions declared in the body, written after it as methods of the same type.
    /// </summary>
    public List<Microsoft.CodeAnalysis.CSharp.Syntax.LocalFunctionStatementSyntax> LocalFunctionList { get; } = [];

    /// <summary>
    /// Gets or sets the number of <see langword="foreach"/> statements translated so far in the body.
    /// </summary>
    public int ForeachCount { get; set; }

    /// <summary>
    /// Gets the numbers of the <see langword="foreach"/> statements translated so far in the body, by their syntax, which the position reads of loop invariants refer to.
    /// </summary>
    public Dictionary<SyntaxNode, int> ForeachNumberTable { get; } = [];

    /// <summary>
    /// Gets or sets the number of <see langword="try"/> statements translated so far in the body.
    /// </summary>
    public int TryCount { get; set; }

    /// <summary>
    /// Gets or sets the number of <see langword="switch"/> statements translated so far in the body.
    /// </summary>
    public int SwitchCount { get; set; }

    /// <summary>
    /// Gets or sets the number of temporary variables created so far in the body.
    /// </summary>
    public int TemporaryCount { get; set; }

    /// <summary>
    /// Gets or sets the number of bound variables of LINQ translations created so far in the body.
    /// </summary>
    public int BoundCount { get; set; }

    /// <summary>
    /// Gets or sets the number of loops with a time limit translated so far in the body.
    /// </summary>
    public int LimitCounterCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the statements of hoisted expressions are written again at the end of the body of a loop, for its condition: their declarations are then written as assignments.
    /// </summary>
    public bool IsReassigning { get; set; }

    /// <summary>
    /// Gets or sets the expression in a direct position, where a call or a creation is translated in place, or <see langword="null"/> if there is none.
    /// </summary>
    public IOperation? DirectOperation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the expression being translated contains a hoisted call or creation, so that its field accesses, reads of pure getters and calls of framework functions are hoisted too.
    /// </summary>
    public bool IsHoistingReads { get; set; }

    /// <summary>
    /// Gets or sets the fields and auto-properties of the structure in a constructor of a structure, whose values are local variables, or <see langword="null"/> in another body.
    /// </summary>
    public HashSet<ISymbol>? StructureMembers { get; set; }

    /// <summary>
    /// Gets or sets the value of the structure built from the local variables of its fields in a constructor of a structure, or <see langword="null"/> in another body.
    /// </summary>
    public string? StructureValue { get; set; }

    /// <summary>
    /// Gets or sets the call that creates a task, written without the test of its exception, which is thrown when the task is awaited, or <see langword="null"/> if there is none.
    /// </summary>
    public IOperation? DeferredCall { get; set; }

    /// <summary>
    /// Gets or sets the method of <see cref="DeferredCall"/>, once its call is written, or <see langword="null"/> before.
    /// </summary>
    public IMethodSymbol? DeferredMethod { get; set; }

    /// <summary>
    /// Gets the task variables declared in the body so far, with the method whose call creates their task (see the Task Variables section of the specification).
    /// </summary>
    public Dictionary<ILocalSymbol, IMethodSymbol> TaskVariableTable { get; } = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets or sets the writer of the checks of the invariants over mutable state, or <see langword="null"/> if the body writes and uses none.
    /// </summary>
    public IInvariantChecks? Checks { get; set; }

    /// <summary>
    /// Gets or sets the writer of what the proof of the contract helpers on objects needs, or <see langword="null"/> if the body needs none.
    /// </summary>
    public IObjectFacts? Facts { get; set; }

    /// <summary>
    /// Creates the name of a new temporary variable, <c>h_</c> followed by its number.
    /// </summary>
    /// <returns>The name.</returns>
    public string CreateTemporary()
        => $"h_{(++TemporaryCount).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Creates the name of the ghost variable of a new loop with a time limit, <c>lc_</c> followed by its number.
    /// </summary>
    /// <returns>The name.</returns>
    public string CreateLimitCounter()
        => $"lc_{(++LimitCounterCount).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Creates the name of a new bound variable of a LINQ translation, <c>i_</c> followed by its number.
    /// </summary>
    /// <returns>The name.</returns>
    public string CreateBoundVariable()
        => $"i_{(++BoundCount).ToString(CultureInfo.InvariantCulture)}";
}
