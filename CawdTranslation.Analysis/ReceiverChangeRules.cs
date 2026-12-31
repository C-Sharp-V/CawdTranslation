namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the methods that change no object that exists on entry except their receiver, and the constructors that change none (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="sources">The compilations of the program.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
internal sealed class ReceiverChangeRules(SourceCompilations sources, MethodAnalysis analysis)
{
    private static readonly HashSet<string> CollectionNamespaces = new(["System.Collections.Generic", "System.Collections.Concurrent", "System.Collections.Immutable"], StringComparer.Ordinal);

    private readonly Dictionary<IMethodSymbol, bool> ConstructorTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a method changes only its receiver: a method of a .NET collection that runs no code of the caller, or the accessor of an auto-property.
    /// </summary>
    /// <param name="method">The method, as called.</param>
    /// <returns><see langword="true"/> if the method changes only its receiver; <see langword="false"/> if it is not known.</returns>
    public bool ChangesOnlyReceiver(IMethodSymbol method)
        => !method.IsStatic && !IsOverridable(method) && (IsCollectionMethod(method) || IsAutoAccessor(sources.ToSourceSymbol(method.OriginalDefinition)));

    /// <summary>
    /// Gets whether a constructor changes only the object that it initializes: it only assigns the fields and the auto-properties of this object.
    /// </summary>
    /// <param name="constructor">The constructor, as called.</param>
    /// <returns><see langword="true"/> if the constructor changes only its object; <see langword="false"/> if it is not known.</returns>
    public bool ChangesOnlyNewObject(IMethodSymbol constructor)
    {
        IMethodSymbol Constructor = sources.ToSourceSymbol(constructor.OriginalDefinition);

        if (Constructor.ContainingType.SpecialType == SpecialType.System_Object)
            return true;

        // A constructor of .NET is declared without a frame clause: Dafny knows that it changes nothing.
        if (!sources.IsOwnSource(Constructor.ContainingType))
            return false;

        if (ConstructorTable.TryGetValue(Constructor, out bool IsKnown))
            return IsKnown;

        // A constructor that creates an object of its own type, directly or not, never returns.
        ConstructorTable[Constructor] = false;

        return ConstructorTable[Constructor] = HasSimpleInitializers(Constructor.ContainingType) && HasSimpleBase(Constructor) && Constructor.DeclaringSyntaxReferences.All(p => p.GetSyntax() is not ConstructorDeclarationSyntax Syntax || IsSimple((SyntaxNode?)Syntax.Body ?? Syntax.ExpressionBody));
    }

    private static bool IsOverridable(IMethodSymbol method)
        => (method.IsVirtual || method.IsAbstract || method.IsOverride) && !method.IsSealed && !method.ContainingType.IsSealed;

    // A delegate given to a method, such as the comparison of Sort, can change anything.
    private static bool IsCollectionMethod(IMethodSymbol method)
        => method.ContainingType is { TypeKind: TypeKind.Class } Type &&
           Type.DeclaringSyntaxReferences.IsEmpty &&
           CollectionNamespaces.Contains(Type.ContainingNamespace.ToDisplayString()) &&
           !method.Parameters.Any(p => p.Type.TypeKind == TypeKind.Delegate);

    private static bool IsAutoAccessor(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol Property && IsAutoProperty(Property);

    private static bool IsAutoProperty(IPropertySymbol property)
        => property.DeclaringSyntaxReferences.Any(p => (p.GetSyntax() is PropertyDeclarationSyntax Syntax && DeclarationRules.IsAutoProperty(Syntax)) || p.GetSyntax() is ParameterSyntax);

    private bool HasSimpleInitializers(INamedTypeSymbol type)
        => DeclarationRules.GetInstanceFields(type).All(p => IsSimple(p.Initializer));

    // The constructor called by the constructor initializer, or the one of the base class that C# calls when there is none.
    private bool HasSimpleBase(IMethodSymbol constructor)
    {
        SyntaxNode? Syntax = constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        SyntaxNode? Initializer = Syntax switch
        {
            ConstructorDeclarationSyntax Declaration => Declaration.Initializer,
            TypeDeclarationSyntax Declaration => Declaration.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault(),
            _ => null,
        };

        return Initializer is not null
            ? sources.FindOperation(Initializer) is IInvocationOperation Call && Call.Arguments.All(IsSimpleOperation) && ChangesOnlyNewObject(Call.TargetMethod)
            : constructor.ContainingType.BaseType?.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty) is IMethodSymbol Base && ChangesOnlyNewObject(Base);
    }

    private bool IsSimple(SyntaxNode? node)
        => node is null || (sources.FindOperation(node) is IOperation Operation && IsSimpleOperation(Operation));

    private bool IsSimpleOperation(IOperation operation)
        => operation.DescendantsAndSelf().All(p => IsSimplePart(p) && (OperatorCalls.FindMethod(p) is not IMethodSymbol Operator || !sources.IsOwnSource(Operator)));

    private bool IsSimplePart(IOperation operation)
        => operation switch
        {
            IAssignmentOperation Assignment => IsOwnTarget(Assignment.Target),
            IIncrementOrDecrementOperation Increment => IsOwnTarget(Increment.Target),
            IEventAssignmentOperation or IForEachLoopOperation or IUsingOperation or IUsingDeclarationOperation => false,
            IObjectCreationOperation Creation => IsSimpleCreation(Creation),
            IArrayCreationOperation or IDelegateCreationOperation => true,
            ICollectionExpressionOperation Collection => IsSimpleCollection(Collection),
            IPropertyReferenceOperation Property when Property.Parent is IAssignmentOperation Assignment && Assignment.Target == Property => true,
            _ => !analysis.IsHoistedCall(operation),
        };

    private bool IsSimpleCreation(IObjectCreationOperation creation)
        => creation.Constructor is IMethodSymbol Constructor && (!sources.IsOwnSource(Constructor.ContainingType) || ChangesOnlyNewObject(Constructor));

    private static bool IsSimpleCollection(ICollectionExpressionOperation collection)
        => collection.Type is IArrayTypeSymbol || (collection.Type is ITypeSymbol Type && Type.DeclaringSyntaxReferences.IsEmpty);

    // A local variable, or a field or an auto-property of this.
    private static bool IsOwnTarget(IOperation target)
        => target switch
        {
            ILocalReferenceOperation => true,
            IFieldReferenceOperation { Instance: IInstanceReferenceOperation } => true,
            IPropertyReferenceOperation { Instance: IInstanceReferenceOperation } Property => Property.Property is { IsIndexer: false, IsVirtual: false, IsAbstract: false, IsOverride: false } && IsAutoProperty(Property.Property),
            ITupleOperation Tuple => Tuple.Elements.All(IsOwnTarget),
            _ => false,
        };
}
