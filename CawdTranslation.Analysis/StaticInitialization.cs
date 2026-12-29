namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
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

        if (!AreUsedFieldsSafe(type, Initializer))
            return false;

        // Dafny rejects a constant that depends on itself, including through the contracts of the functions that its value calls.
        InitializationPath Dependencies = new(sources, type, conditions);

        Dependencies.Add(Initializer);
        return !Dependencies.StaticFields.Contains(field.Member, SymbolEqualityComparer.Default);
    }

    /// <summary>
    /// Gets the postconditions of a constructor that are always true for the object that a static field contains.
    /// </summary>
    /// <param name="type">The type that declares the field.</param>
    /// <param name="field">The field.</param>
    /// <returns>The postconditions, until the first one that cannot be used, or <see langword="null"/> if there is none, or if one of the preconditions cannot be used.</returns>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    public CreationFacts? GetCreationFacts(INamedTypeSymbol type, InstanceField field)
    {
        if (field is not { IsReadOnly: true, Initializer: EqualsValueClauseSyntax Initializer } || GetPlainCreation(field, Initializer) is not { Constructor: IMethodSymbol Constructor } Creation)
            return null;

        List<BoundCondition> ConditionList = conditions.GetBoundConditions(sources.ToSourceSymbol(Constructor));

        if (!ConditionList.Any(p => p.Condition.IsPostcondition) || !IsSafe(type, field) || !AreUsedFieldsSafe(type, Initializer) || UsesOwnFields(type, Initializer))
            return null;

        ImmutableArray<BoundCondition> Preconditions = [.. ConditionList.Where(p => !p.Condition.IsPostcondition)];

        if (!Preconditions.All(p => IsLastingFact(type, p, Creation)))
            return null;

        // A postcondition can be well-formed only because of the previous ones.
        ImmutableArray<BoundCondition> Postconditions = [.. ConditionList.Where(p => p.Condition.IsPostcondition).TakeWhile(p => IsLastingFact(type, p, Creation))];

        return Postconditions.IsEmpty ? null : new CreationFacts(Creation, Preconditions, Postconditions);
    }

    // Whether the code of an initializer uses a static field of its own type. The proof of this code would then rely on the facts that it must establish.
    private bool UsesOwnFields(INamedTypeSymbol type, EqualsValueClauseSyntax initializer)
    {
        InitializationPath Path = new(sources, type);

        Path.Add(initializer);
        return Path.StaticFields.Any(p => p.ContainingType.Equals(type, SymbolEqualityComparer.Default));
    }

    // The creation of an object by a constructor with a source, stored with its own type. An object initializer can change what the constructor ensures.
    private IObjectCreationOperation? GetPlainCreation(InstanceField field, EqualsValueClauseSyntax initializer)
        => GetValue(initializer) is IOperation Value && OperationRules.StripImplicitConversion(Value) is IObjectCreationOperation { Initializer: null, Type: INamedTypeSymbol { IsGenericType: false } Created, Constructor: IMethodSymbol Constructor } Creation &&
           Created.Equals(field.Type, SymbolEqualityComparer.Default) &&
           field.Type.NullableAnnotation != NullableAnnotation.Annotated &&
           !sources.ToSourceSymbol(Constructor).DeclaringSyntaxReferences.IsEmpty
            ? Creation
            : null;

    // Whether a condition remains true after the creation: it reads no mutable state. The function of the static state has the condition in its contract, so
    // Dafny would reject a condition that depends on a static field, which this function gives.
    private bool IsLastingFact(INamedTypeSymbol type, BoundCondition condition, IObjectCreationOperation creation)
        => analysis.FindStatefulPart(condition.Operation, condition.Synthetic) is null &&
           !UsesStaticFields(type, condition.Operation) &&
           GetUsedArguments(condition, creation) is List<IArgumentOperation> ArgumentList &&
           ArgumentList.All(p => p.Parameter?.RefKind == RefKind.None && IsExact(p.Value) && !UsesStaticFields(type, p.Value));

    /// <summary>
    /// Gets the arguments of a creation for the parameters that a condition of the constructor uses.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="creation">The creation.</param>
    /// <returns>The arguments, in the order of the parameters.</returns>
    public static List<IArgumentOperation> GetUsedArguments(BoundCondition condition, IObjectCreationOperation creation)
    {
        HashSet<int> OrdinalSet = [.. condition.Operation.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Where(p => p.Parameter.ContainingSymbol.Equals(condition.Synthetic, SymbolEqualityComparer.Default)).Select(p => p.Parameter.Ordinal)];

        return [.. creation.Arguments.Where(p => p.Parameter is IParameterSymbol Parameter && OrdinalSet.Contains(Parameter.Ordinal)).OrderBy(p => p.Parameter?.Ordinal)];
    }

    private bool UsesStaticFields(INamedTypeSymbol type, IOperation operation)
    {
        InitializationPath Path = new(sources, type, conditions);

        Path.Add(operation);
        return Path.StaticFields.Count > 0;
    }

    // Whether the readonly fields that the code of an initializer reads are all safe.
    private bool AreUsedFieldsSafe(INamedTypeSymbol type, EqualsValueClauseSyntax initializer)
    {
        InitializationPath Path = new(sources, type);

        Path.Add(initializer);
        return Path.StaticFields.All(IsSafeMember);
    }

    private IOperation? GetValue(EqualsValueClauseSyntax initializer)
        => sources.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer.Value) is IOperation Operation ? OperationRules.GetConvertedOperation(Operation) : null;

    private bool IsExactValue(EqualsValueClauseSyntax initializer)
        => GetValue(initializer) is IOperation Value && IsExact(Value);

    private bool IsExact(IOperation value)
        => !value.DescendantsAndSelf().Any(p => p is IDelegateCreationOperation or IAnonymousFunctionOperation) &&
           analysis.FindStatefulPart(value, member: null) is null &&
           !analysis.NeedsHoisting(value);

    private bool IsSafeMember(ISymbol member)
        => DeclarationRules.GetStaticFields(member.ContainingType).FirstOrDefault(p => p.Member.Equals(member, SymbolEqualityComparer.Default)) is InstanceField Field && (!Field.IsReadOnly || IsSafe(member.ContainingType, Field));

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
