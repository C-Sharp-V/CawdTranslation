namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds symbols and semantic models in the compilations of a translation, and in the copies of these compilations where conditions are bound.
/// </summary>
/// <param name="compilations">The compilations whose code can be translated.</param>
/// <param name="references">The compilation of the reference assemblies when the framework is built, or <see langword="null"/>.</param>
internal sealed class SourceCompilations(ImmutableArray<Compilation> compilations, Compilation? references = null)
{
    private readonly Dictionary<SyntaxTree, SemanticModel> ModelTable = [];

    // The compilations where conditions are bound, with the compilation whose tree they replace.
    private readonly Dictionary<IAssemblySymbol, Compilation> OriginalTable = new(SymbolEqualityComparer.Default);

    // The references to the class of the contract helpers, one for each compilation whose conditions use them.
    private readonly Dictionary<Compilation, MetadataReference> ProofTable = [];

    /// <summary>
    /// Gets the syntax trees of the compilations.
    /// </summary>
    public IEnumerable<SyntaxTree> SyntaxTrees
        => compilations.SelectMany(p => p.SyntaxTrees);

    /// <summary>
    /// Gets the compilation that contains a syntax tree.
    /// </summary>
    /// <param name="tree">The syntax tree.</param>
    /// <exception cref="InvalidOperationException">No compilation contains the syntax tree.</exception>
    public Compilation GetCompilation(SyntaxTree tree)
        => compilations.First(p => p.ContainsSyntaxTree(tree));

    /// <summary>
    /// Gets whether one of the compilations has an assembly name.
    /// </summary>
    /// <param name="name">The name of the assembly, without case.</param>
    /// <returns><see langword="true"/> if a compilation has this assembly name; otherwise, <see langword="false"/>.</returns>
    public bool HasAssembly(string name)
        => compilations.Any(p => string.Equals(p.Assembly.Identity.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Finds a type visible from one of the compilations by its name.
    /// </summary>
    /// <param name="fullName">The full metadata name of the type.</param>
    /// <returns>The type, or <see langword="null"/> if it is not found.</returns>
    public INamedTypeSymbol? FindType(string fullName)
        => compilations.Select(p => p.GetTypeByMetadataName(fullName)).FirstOrDefault(p => p is not null);

    /// <summary>
    /// Finds a compilation that references an assembly.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The compilation, one of the list or the compilation of the reference assemblies, or <see langword="null"/> if there is none.</returns>
    public Compilation? FindReferencingCompilation(IAssemblySymbol assembly)
        => (references is null ? compilations : compilations.Add(references)).FirstOrDefault(p => p.SourceModule.ReferencedAssemblySymbols.Contains(assembly, SymbolEqualityComparer.Default));

    /// <summary>
    /// Adds the semantic model of a syntax tree that replaces a tree of a compilation, in a copy of that compilation where conditions are bound.
    /// </summary>
    /// <param name="model">The semantic model.</param>
    /// <param name="original">The compilation whose tree is replaced.</param>
    public void AddCopy(SemanticModel model, Compilation original)
    {
        ModelTable[model.SyntaxTree] = model;
        OriginalTable[model.Compilation.Assembly] = original;
    }

    /// <summary>
    /// Adds the class of the contract helpers to a copy of a compilation where conditions are bound, if one of the conditions can use it.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <param name="original">The compilation.</param>
    /// <param name="options">The options of the syntax trees of the compilation.</param>
    /// <param name="textList">The texts of the conditions.</param>
    /// <returns>The copy, with the class if it is needed.</returns>
    public Compilation AddProof(Compilation copy, Compilation original, ParseOptions options, IEnumerable<string> textList)
    {
        if (!textList.Any(ProofRules.IsHelperCandidate))
            return copy;

        if (!ProofTable.TryGetValue(original, out MetadataReference? Reference))
        {
            Reference = ProofRules.CreateCompilation(original).ToMetadataReference();
            ProofTable.Add(original, Reference);
        }

        return copy.AddReferences(Reference).AddSyntaxTrees(ProofRules.CreateUsingTree(options));
    }

    /// <summary>
    /// Gets the semantic model of a syntax tree of one of the compilations.
    /// </summary>
    /// <param name="tree">The syntax tree.</param>
    /// <returns>The semantic model.</returns>
    public SemanticModel GetSemanticModel(SyntaxTree tree)
    {
        if (!ModelTable.TryGetValue(tree, out SemanticModel? Model))
        {
            Model = GetCompilation(tree).GetSemanticModel(tree);
            ModelTable.Add(tree, Model);
        }

        return Model;
    }

    /// <summary>
    /// Gets the operation of a syntax node of one of the compilations.
    /// </summary>
    /// <typeparam name="TOperation">The kind of operation.</typeparam>
    /// <param name="node">The syntax node.</param>
    /// <returns>The operation.</returns>
    /// <exception cref="InvalidOperationException">The node has no operation of this kind.</exception>
    public TOperation GetOperation<TOperation>(SyntaxNode node)
        where TOperation : class, IOperation
        => FindOperation(node) as TOperation ?? throw new InvalidOperationException($"The node {node} has no operation of the expected kind.");

    /// <summary>
    /// Finds the operation of a syntax node of one of the compilations.
    /// </summary>
    /// <param name="node">The syntax node.</param>
    /// <returns>The operation, or <see langword="null"/> if there is none.</returns>
    /// <remarks>
    /// The operation of an expression in parentheses, or with the null-forgiving operator, is that of the expression.
    /// </remarks>
    public IOperation? FindOperation(SyntaxNode node)
        => GetSemanticModel(node.SyntaxTree).GetOperation(StripExpression(node));

    /// <summary>
    /// Gets the type with a source that corresponds to a type of the assembly of one of the compilations.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="source">The type with a source, if the assembly of the type is the assembly of a compilation.</param>
    /// <returns><see langword="true"/> if the assembly of the type is the assembly of a compilation; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The type belongs to another version of the assembly of a compilation, or is not found in it.</exception>
    public bool TryResolve(INamedTypeSymbol type, [NotNullWhen(true)] out INamedTypeSymbol? source)
    {
        AssemblyIdentity Identity = type.ContainingAssembly.Identity;
        source = null;

        foreach (Compilation Item in compilations)
        {
            AssemblyIdentity ItemIdentity = Item.Assembly.Identity;

            if (!string.Equals(ItemIdentity.Name, Identity.Name, StringComparison.OrdinalIgnoreCase))
                continue;

            if (ItemIdentity.Version != Identity.Version)
                throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} belongs to version {Identity.Version} of the assembly {Identity.Name}, but the compilation of that assembly has version {ItemIdentity.Version}.", Location.None, type);

            source = DocumentationCommentId.GetFirstSymbolForDeclarationId(Identifiers.GetTypeId(type), Item) as INamedTypeSymbol
                     ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} is not found in the compilation of the assembly {Identity.Name}.", Location.None, type);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the symbol of the source of a type of another compilation of the list, constructed with the same type arguments, or the type itself if it has a
    /// source or belongs to no compilation of the list.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type with a source, or the type itself.</returns>
    /// <exception cref="UnsupportedException">The type belongs to another version of the assembly of a compilation, or is not found in it.</exception>
    public INamedTypeSymbol ToSourceType(INamedTypeSymbol type)
        => IsOwnSource(type) || !TryResolve(type.OriginalDefinition, out INamedTypeSymbol? Source) ? type :
           type.IsGenericType && !type.IsUnboundGenericType && !type.Equals(type.OriginalDefinition, SymbolEqualityComparer.Default) ? Source.Construct([.. type.TypeArguments]) :
           Source;

    /// <summary>
    /// Gets the symbol of the source of a member of a type of another compilation of the list, the member with the same documentation comment ID, in the type
    /// constructed with the same type arguments, or the member itself if it has a source or its type belongs to no compilation of the list.
    /// </summary>
    /// <typeparam name="T">The kind of member.</typeparam>
    /// <param name="member">The member.</param>
    /// <returns>The member with a source, or the member itself.</returns>
    /// <exception cref="UnsupportedException">The member is not found in the compilation of its assembly.</exception>
    public T ToSourceSymbol<T>(T member)
        where T : class, ISymbol
    {
        if (IsOwnSource(member) || member.ContainingType is not INamedTypeSymbol Containing)
            return member;

        INamedTypeSymbol SourceType = ToSourceType(Containing);

        if (SourceType.Equals(Containing, SymbolEqualityComparer.Default))
            return member;

        string MemberId = Identifiers.GetMemberId(member.OriginalDefinition);
        T Source = SourceType.GetMembers(member.Name).OfType<T>().FirstOrDefault(p => Identifiers.GetMemberId(p.OriginalDefinition) == MemberId)
                   ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {member.ToDisplayString()} is not found in the compilation of the assembly {Containing.ContainingAssembly.Identity.Name}.", Location.None, member);

        return Source is IMethodSymbol { IsGenericMethod: true } Method && member is IMethodSymbol { IsGenericMethod: true } Constructed && !Constructed.Equals(Constructed.OriginalDefinition, SymbolEqualityComparer.Default)
            ? (T)(ISymbol)Method.Construct([.. Constructed.TypeArguments])
            : Source;
    }

    /// <summary>
    /// Gets whether a symbol has a source that the translation uses as is: the source of a compilation of the list, or of a copy where conditions are bound. A
    /// symbol of another compilation of the list seen through a compilation reference has a source too, but can be a copy that Roslyn makes for the referencing
    /// compilation, whose members are not the symbols of the semantic model of the source: it is replaced by the symbol of that compilation. A symbol with a
    /// source whose assembly is not the assembly of a compilation of the list is used as is.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="true"/> if the symbol is used as is; otherwise, <see langword="false"/>.</returns>
    public bool IsOwnSource(ISymbol symbol)
        => !symbol.DeclaringSyntaxReferences.IsEmpty &&
           (symbol.ContainingAssembly is not IAssemblySymbol Assembly ||
            compilations.Any(p => SymbolEqualityComparer.Default.Equals(p.Assembly, Assembly)) ||
            OriginalTable.ContainsKey(Assembly) ||
            !HasAssembly(Assembly.Identity.Name));

    /// <summary>
    /// Gets the type of the compilation of a symbol from the compilation where a condition is bound: the type with the same documentation comment ID in the
    /// compilation whose tree the copy replaces.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type of the original compilation, or the type itself.</returns>
    public INamedTypeSymbol ToOriginalType(INamedTypeSymbol type)
        => OriginalTable.TryGetValue(type.ContainingAssembly, out Compilation? Original) &&
           DocumentationCommentId.GetFirstSymbolForDeclarationId(Identifiers.GetTypeId(type.OriginalDefinition), Original) is INamedTypeSymbol OriginalType
            ? OriginalType
            : type;

    /// <summary>
    /// Gets the method of the compilation of a symbol from the compilation where a condition is bound: the method with the same documentation comment ID in the
    /// compilation whose tree the copy replaces.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The method of the original compilation, or the method itself.</returns>
    public IMethodSymbol ToOriginalMethod(IMethodSymbol method)
        => OriginalTable.TryGetValue(method.ContainingAssembly, out Compilation? Original) &&
           method.OriginalDefinition.GetDocumentationCommentId() is string Id &&
           DocumentationCommentId.GetFirstSymbolForDeclarationId(Id, Original) is IMethodSymbol OriginalMethod
            ? OriginalMethod
            : method;

    // Roslyn has no operation for the parentheses and the null-forgiving operator.
    private static SyntaxNode StripExpression(SyntaxNode node)
        => node switch
        {
            ParenthesizedExpressionSyntax Parenthesized => StripExpression(Parenthesized.Expression),
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } Suppressed => StripExpression(Suppressed.Operand),
            _ => node,
        };
}
