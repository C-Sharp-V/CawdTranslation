namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the calls whose result depends only on their arguments, so that the contract helper <c>Succeeds</c> can name it (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the program.</param>
/// <param name="catalog">The conditions of the contract catalog.</param>
internal sealed partial class NamedCallRules(FrameworkDescription framework, SourceCompilations sources, CatalogConditions catalog)
{
    private static readonly HashSet<string> CollectionNamespaces = new(["System.Collections.Generic", "System.Collections.Immutable", "System.Linq", "System.Text"], StringComparer.Ordinal);

    private static readonly HashSet<string> ValueTypeNames = new(["System.Guid", "System.TimeSpan", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.Int128", "System.UInt128", "System.Half", "System.Numerics.BigInteger"], StringComparer.Ordinal);

    // The types of the positions [^1] and [..^1], which a package can declare for a framework that doesn't have them.
    private static readonly HashSet<string> PositionTypeNames = new(["System.Index", "System.Range"], StringComparer.Ordinal);

    // The methods that read a text. Those that use the current culture are assumed to give the same result for the same text, as if the culture never changed.
    private static readonly HashSet<string> ReadingMethodNames = new(["TryParse", "TryParseExact", "TryCreate"], StringComparer.Ordinal);

    private static readonly HashSet<string> ComparisonNames = new([nameof(Equals), nameof(GetHashCode), "CompareTo", "Compare"], StringComparer.Ordinal);

    private readonly Dictionary<IMethodSymbol, string?> ReasonTable = new(SymbolEqualityComparer.Default);

    private readonly StaticValueRules StaticValues = new(sources);

    private HashSet<string>? NameSet;

    /// <summary>
    /// Gets whether a condition of the program or of the catalog can name the result of a method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if a condition contains the name of the method in <c>Succeeds</c>; otherwise, <see langword="false"/>.</returns>
    public bool IsNamed(IMethodSymbol method)
    {
        NameSet ??= [.. sources.SyntaxTrees.Select(p => p.ToString()).Where(p => p.Contains(ProofRules.SucceedsName, StringComparison.Ordinal)).SelectMany(p => NameRegex().Matches(p)).Select(p => p.Groups[1].Value)];

        return method.ReturnType.SpecialType == SpecialType.System_Boolean && (NameSet.Contains(method.Name) || IsNamedInCatalog(method));
    }

    /// <summary>
    /// Finds why the result of a call can depend on something else than its arguments.
    /// </summary>
    /// <param name="method">The called method or constructor.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The end of a sentence that gives the reason, or <see langword="null"/> if the result depends only on the arguments.</returns>
    public string? FindReason(IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments)
        => FindArgumentReason(method, arguments) ?? FindMethodReason(method);

    /// <summary>
    /// Finds why a call cannot be named by its arguments: they must be values that cannot change.
    /// </summary>
    /// <param name="method">The called method or constructor.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The end of a sentence that gives the reason, or <see langword="null"/> if there is none.</returns>
    public static string? FindArgumentReason(IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments)
        => method.MethodKind == MethodKind.LocalFunction || (!method.IsStatic && method.MethodKind != MethodKind.Constructor) ? $"{method.Name} is not a static method" :
           method.IsGenericMethod || method.ContainingType.IsGenericType ? $"{method.Name} is generic" :
           arguments.FirstOrDefault(p => !IsImmutableArgument(p)) is IArgumentOperation Argument ? $"the argument {Argument.Syntax} is not a value that cannot change" :
           null;

    /// <summary>
    /// Finds why the result of a method can depend on something else than its arguments.
    /// </summary>
    /// <param name="method">The method or the constructor.</param>
    /// <returns>The end of a sentence that gives the reason, or <see langword="null"/> if the result depends only on the arguments.</returns>
    public string? FindMethodReason(IMethodSymbol method)
    {
        IMethodSymbol Method = sources.ToSourceSymbol(method.OriginalDefinition);

        if (!sources.IsOwnSource(Method.ContainingType))
            return FindExternalReason(Method);

        if (ReasonTable.TryGetValue(Method, out string? Known))
            return Known;

        // A method is checked with the methods that it calls. A method that is being checked is not checked again, so that only the result of the first is final.
        HashSet<IMethodSymbol> VisitedSet = new(SymbolEqualityComparer.Default);
        string? Reason = FindSourceReason(Method, VisitedSet);

        ReasonTable[Method] = Reason;
        return Reason;
    }

    [GeneratedRegex(@"\bSucceeds\s*\(\s*(?:\w+\s*\.\s*)*(\w+)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();

    private static bool IsImmutableArgument(IArgumentOperation argument)
        => argument.Parameter switch
        {
            { RefKind: RefKind.Out } => true,
            { RefKind: RefKind.None or RefKind.In, Type: ITypeSymbol Type } => IsImmutableType(Type) || ProofRules.IsInvariantCulture(argument.Value),
            _ => false,
        };

    private static bool IsImmutableType(ITypeSymbol type)
        => type.SpecialType is (>= SpecialType.System_Boolean and <= SpecialType.System_String) or SpecialType.System_DateTime ||
           type.TypeKind == TypeKind.Enum ||
           TypeRules.IsExternalValueType(type) ||
           ValueTypeNames.Contains(type.ToDisplayString()) ||
           (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } Nullable && IsImmutableType(Nullable.TypeArguments[0]));

    private bool IsReadingMethod(IMethodSymbol method)
        => method.IsStatic && ReadingMethodNames.Contains(method.Name) && framework.IsRuntimeAssembly(method.ContainingAssembly.Name);

    // A method of another package is trusted if a contract of this package names it, since the method was checked with this contract.
    private bool IsNamedInCatalog(IMethodSymbol method)
        => !sources.IsOwnSource(method) &&
           !framework.IsRuntimeAssembly(method.ContainingAssembly.Name) &&
           method.ContainingType.GetMembers().OfType<IMethodSymbol>().SelectMany(catalog.GetConditions).Any(p => p.Operation is IOperation Operation && Operation.DescendantsAndSelf().Any(q => q is IInvocationOperation Call && ProofRules.IsNamedCall(q) && Identifiers.GetMemberId(Call.TargetMethod) == Identifiers.GetMemberId(method)));

    private string? FindExternalReason(IMethodSymbol method)
        => (framework.IsFunction(method, out bool ReadsNoState) && ReadsNoState) || IsReadingMethod(method) || IsValueMethod(method) || IsInvariantCultureGetter(method) || LoopInvariantRules.IsLoopClass(method.ContainingType) || IsNamedInCatalog(method)
            ? null
            : $"the result of {method.ToDisplayString()} is not known to depend only on its arguments";

    private static bool IsInvariantCultureGetter(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol { Name: nameof(CultureInfo.InvariantCulture) } && method.ContainingType.ToDisplayString() == "System.Globalization.CultureInfo";

    // The creation of an object, or a member of a collection or an array, which was created in the method, or of a value. The hash code of an object is different each time that the program runs.
    private static bool IsValueMethod(IMethodSymbol method)
        => method.Name != nameof(GetHashCode) &&
           (CollectionNamespaces.Contains(method.ContainingNamespace.ToDisplayString()) ||
            method.ContainingType.SpecialType == SpecialType.System_Array ||
            (method.ContainingType.SpecialType == SpecialType.System_Object && method.MethodKind == MethodKind.Constructor) || (!method.IsStatic && IsImmutableType(method.ContainingType)));

    private string? FindSourceReason(IMethodSymbol method, HashSet<IMethodSymbol> visitedSet)
    {
        IMethodSymbol Method = sources.ToSourceSymbol(method.OriginalDefinition);

        // A guard gives no result, and the translation proves that it doesn't throw.
        return GuardRules.IsArgumentGuard(Method) || PositionTypeNames.Contains(Method.ContainingType.ToDisplayString()) ? null :
               !sources.IsOwnSource(Method.ContainingType) ? FindExternalReason(Method) :
               !visitedSet.Add(Method) ? null :
               IsOverridable(Method) ? $"{Method.Name} can be overridden" :
               Method.IsAsync ? $"{Method.Name} is asynchronous" :
               FindBodyReason(Method, visitedSet);
    }

    private static bool IsOverridable(IMethodSymbol method)
        => (method.IsAbstract || method.IsVirtual || method.IsOverride) && !method.IsSealed && !method.ContainingType.IsSealed;

    private string? FindBodyReason(IMethodSymbol method, HashSet<IMethodSymbol> visitedSet)
    {
        List<IOperation> OperationList = [.. method.DeclaringSyntaxReferences.Select(p => sources.FindOperation(p.GetSyntax())).OfType<IOperation>()];

        return method.MethodKind == MethodKind.Constructor ? FindCreationReason(method.ContainingType, visitedSet) ?? FindOperationReason([.. OperationList, .. GetInitializers(method.ContainingType)], visitedSet) :
               OperationList.Count == 0 && !IsUnchangedAccessor(method) ? $"{method.Name} has no body" :
               FindOperationReason(OperationList, visitedSet);
    }

    // The initializers of the fields run in a constructor.
    private IEnumerable<IOperation> GetInitializers(INamedTypeSymbol type)
        => DeclarationRules.GetInstanceFields(type).Select(p => p.Initializer).OfType<SyntaxNode>().Select(sources.FindOperation).OfType<IOperation>();

    // The accessor of an auto-property of an object created in the method, which has no operation.
    private static bool IsUnchangedAccessor(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol { IsStatic: false };

    // The code that runs for an object without a call in the source: the constructor of the base class, and the comparisons that a collection makes.
    private string? FindCreationReason(INamedTypeSymbol type, HashSet<IMethodSymbol> visitedSet)
    {
        IEnumerable<IMethodSymbol> ImplicitMethods = type.GetMembers().OfType<IMethodSymbol>().Where(p => !p.IsImplicitlyDeclared && ComparisonNames.Contains(p.Name));

        if (type.BaseType is INamedTypeSymbol Base && sources.IsOwnSource(Base) && Base.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty) is IMethodSymbol Constructor)
            ImplicitMethods = ImplicitMethods.Append(Constructor);

        return ImplicitMethods.Select(p => FindSourceReason(p, visitedSet)).FirstOrDefault(p => p is not null);
    }

    private string? FindOperationReason(List<IOperation> operationList, HashSet<IMethodSymbol> visitedSet)
        => operationList.SelectMany(p => p.DescendantsAndSelf()).Select(p => FindPartReason(p, visitedSet)).FirstOrDefault(p => p is not null);

    private string? FindPartReason(IOperation operation, HashSet<IMethodSymbol> visitedSet)
        => operation switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsConst: false } Field } => FindStaticReason(operation, Field, Field.Type, Field.IsReadOnly),
            IPropertyReferenceOperation { Property: { IsStatic: true } Property } when GuardedState.IsAutoProperty(sources.ToSourceSymbol(Property)) => FindStaticReason(operation, Property, Property.Type, isReadOnly: false),
            IEventAssignmentOperation or IAwaitOperation or ILockOperation or IUsingOperation or IUsingDeclarationOperation or IDynamicInvocationOperation or ITypeParameterObjectCreationOperation => $"it contains {operation.Syntax.GetFirstToken()}",
            IForEachLoopOperation Loop when IsOwnCollection(Loop.Collection) => $"{Loop.Collection.Syntax} is not a collection of .NET",
            _ => GetCalledMethods(operation).Select(p => FindSourceReason(p, visitedSet)).FirstOrDefault(p => p is not null),
        };

    private string? FindStaticReason(IOperation operation, ISymbol member, ITypeSymbol type, bool isReadOnly)
    {
        ISymbol Member = sources.ToSourceSymbol(member);

        return !IsImmutableType(type) ? $"{operation.Syntax} can change" :
               sources.IsOwnSource(Member) ? StaticValues.FindChangeReason(Member) is string Reason ? $"{operation.Syntax} {Reason}" : null :
               isReadOnly ? null :
               $"{operation.Syntax} can change";
    }

    private bool IsOwnCollection(IOperation collection)
        => OperationRules.StripImplicitConversion(collection).Type is ITypeSymbol Type && Type is not IArrayTypeSymbol && sources.IsOwnSource(Type);

    // Local functions and lambdas are parts of the method that declares them, and their code is checked with it.
    private static IEnumerable<IMethodSymbol> GetCalledMethods(IOperation operation)
    {
        IEnumerable<IMethodSymbol?> Methods = operation switch
        {
            IInvocationOperation Invocation => [Invocation.TargetMethod],
            IObjectCreationOperation Creation => [Creation.Constructor],
            IMethodReferenceOperation Reference => [Reference.Method],
            IPropertyReferenceOperation { Property: IPropertySymbol Property } => [Property.GetMethod, Property.SetMethod],
            _ => [OperatorCalls.FindMethod(operation)],
        };

        return Methods.OfType<IMethodSymbol>().Where(p => p.MethodKind is not (MethodKind.LocalFunction or MethodKind.DelegateInvoke));
    }
}
