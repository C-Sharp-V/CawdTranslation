namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the static readonly fields whose value is known (see the Known Static Values section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
internal sealed class StaticInitialization(SourceCompilations sources, ContractConditions conditions, MethodAnalysis analysis)
{
    private readonly Dictionary<ISymbol, bool> SafeTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether the value of a static field is known: it is <see langword="readonly"/>, no code can read it before it is set, and its initializer reads no mutable state.
    /// </summary>
    /// <param name="type">The type that declares the field.</param>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> if the value of the field is the value of its initializer everywhere; otherwise, <see langword="false"/>.</returns>
    public bool IsKnownValue(INamedTypeSymbol type, InstanceField field)
    {
        if (field is not { IsReadOnly: true, Initializer: EqualsValueClauseSyntax Initializer } || !IsSafe(type, field) || !IsExactValue(Initializer))
            return false;

        InitializationPath Path = new(sources, type);

        Path.Add(Initializer);

        if (!Path.StaticFields.All(IsSafeMember))
            return false;

        // Dafny rejects a constant that depends on itself, including through the contracts of the functions that its value calls.
        InitializationPath Dependencies = new(sources, type, conditions);

        Dependencies.Add(Initializer);
        return !Dependencies.StaticFields.Contains(field.Member, SymbolEqualityComparer.Default);
    }

    private bool IsExactValue(EqualsValueClauseSyntax initializer)
    {
        if (sources.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer.Value) is not IOperation Operation)
            return false;

        IOperation Value = OperationRules.GetConvertedOperation(Operation);

        return !Value.DescendantsAndSelf().Any(p => p is IDelegateCreationOperation or IAnonymousFunctionOperation) &&
               analysis.FindStatefulPart(Value, member: null) is null &&
               !analysis.NeedsHoisting(Value);
    }

    private bool IsSafeMember(ISymbol member)
        => DeclarationRules.GetStaticFields(member.ContainingType).FirstOrDefault(p => p.Member.Equals(member, SymbolEqualityComparer.Default)) is InstanceField Field && IsSafe(member.ContainingType, Field);

    // Whether no code can read a field before it is set.
    private bool IsSafe(INamedTypeSymbol type, InstanceField field)
    {
        if (!SafeTable.TryGetValue(field.Member, out bool IsFieldSafe))
        {
            IsFieldSafe = type.StaticConstructors.All(p => p.IsImplicitlyDeclared) && (field.Initializer is null || !IsReadEarly(type, field.Member, field.Initializer));
            SafeTable.Add(field.Member, IsFieldSafe);
        }

        return IsFieldSafe;
    }

    // Whether the initializers that run until a field is set can read it. C# doesn't define the order of the parts of a type, so the initializers of the other
    // parts can all run before.
    private bool IsReadEarly(INamedTypeSymbol type, ISymbol member, EqualsValueClauseSyntax initializer)
    {
        TypeDeclarationSyntax? FieldPart = initializer.FirstAncestorOrSelf<TypeDeclarationSyntax>();
        InitializationPath Path = new(sources, type);

        foreach (TypeDeclarationSyntax Part in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type))
        {
            foreach (EqualsValueClauseSyntax Item in InitializationPath.GetInitializers(Part, isStatic: true))
                if (Part != FieldPart || Item.SpanStart <= initializer.SpanStart)
                    Path.Add(Item);
        }

        return !Path.IsComplete || Path.StaticFields.Contains(member, SymbolEqualityComparer.Default);
    }
}
