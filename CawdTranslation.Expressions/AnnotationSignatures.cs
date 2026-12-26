namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Finds the methods whose types differ in nullable annotations from those of the method they override or implement, which have a dispatcher method.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="contracts">Translates the conditions of contracts and the nullable analysis attributes to the <c>requires</c> and <c>ensures</c> clauses of methods.</param>
internal sealed class AnnotationSignatures(FrameworkDescription framework, MemberResolver members, MethodAnalysis analysis, ConversionWriter conversions, ContractWriter contracts)
{
    // The method whose types the dispatcher of a method takes, or null if the method has the types of the method that it overrides or implements.
    private readonly Dictionary<IMethodSymbol, IMethodSymbol?> AnnotationSignatureTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the first declaration of the method that a method of the compilation overrides or implements, constructed with the type arguments of its type, if their translated parameter
    /// or return types differ in the annotation of the types themselves: the method then gets a dispatcher method with the types of that method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The overridden or implemented method, or <see langword="null"/> if the types are the same.</returns>
    /// <exception cref="UnsupportedException">The types differ in the annotations of their type arguments or elements, or the method cannot have a dispatcher.</exception>
    public IMethodSymbol? GetAnnotationSignature(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (!AnnotationSignatureTable.TryGetValue(Method, out IMethodSymbol? Signature))
        {
            Signature = FindAnnotationSignature(Method);
            AnnotationSignatureTable[Method] = Signature;
        }

        return Signature;
    }

    /// <summary>
    /// Gets whether a call of a method, or of an accessor, through the type that declares it calls its implementation method: a method with a dispatcher that
    /// has the types of the method it overrides or implements, and that cannot be overridden.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the call calls the implementation method; otherwise, <see langword="false"/>.</returns>
    public bool CallsAnnotationImplementation(IMethodSymbol method)
        => !method.IsVirtual && !method.IsOverride && !method.IsAbstract && GetAnnotationSignature(members.ResolveMember(method, Location.None)) is not null;

    private IMethodSymbol? FindAnnotationSignature(IMethodSymbol method)
    {
        if (method.DeclaringSyntaxReferences.IsEmpty)
            return null;

        // The method that it overrides can itself have the types of another one, so the types are compared with those of the first declaration.
        IMethodSymbol Implemented = Identifiers.GetFirstDeclaration(method, framework);

        if (SymbolEqualityComparer.Default.Equals(Implemented, method))
            return null;

        Location MethodLocation = DeclarationRules.GetLocation(method);
        bool IsDifferent = false;

        for (int i = 0; i < method.Parameters.Length; i++)
            IsDifferent |= !IsSameSequence(method.Parameters[i], Implemented.Parameters[i], MethodLocation) && IsAnnotationDifferent(method, method.Parameters[i].Type, Implemented.Parameters[i].Type, MethodLocation);

        // A task type is compared through its result type, which is the translated return type.
        if (TypeRules.GetResultType(method) is ITypeSymbol ResultType && TypeRules.GetResultType(Implemented) is ITypeSymbol ImplementedResultType)
            IsDifferent |= IsAnnotationDifferent(method, ResultType, ImplementedResultType, MethodLocation);

        if (!IsDifferent)
            return null;

        // A dispatcher restates neither the contracts of the method, which apply to its own types, nor the values of its out and ref parameters. An init accessor
        // has no method, and a virtual or overriding pure getter has its function in each Dafny class.
        return method.IsAbstract || !IsDispatchedKind(method) || method.Parameters.Any(DeclarationRules.IsReferenceParameter) || HasContractClauses(method)
            ? throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The method {method.ToDisplayString()} differs from {Implemented.ToDisplayString()} in the nullable annotations of its parameters or return value, and is abstract, an init accessor, a virtual or overriding pure getter, or has ref or out parameters or contracts.", MethodLocation)
            : Implemented;
    }

    // Whether two parameters are sequence parameters with the same translated element type. The interface IEnumerable<T> is not translated, since it would be
    // required as a type of the program.
    private bool IsSameSequence(IParameterSymbol parameter, IParameterSymbol implementedParameter, Location location)
        => analysis.IsSequenceParameter(parameter) &&
           analysis.IsSequenceParameter(implementedParameter.OriginalDefinition) &&
           parameter.Type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] } &&
           implementedParameter.Type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ImplementedElementType] } &&
           conversions.GetDafnyTypeText(ElementType, location) == conversions.GetDafnyTypeText(ImplementedElementType, location);

    // Whether the translated types differ, in which case only the annotation of the type itself, and not those of its type arguments or elements, can differ.
    private bool IsAnnotationDifferent(IMethodSymbol method, ITypeSymbol type, ITypeSymbol implementedType, Location location)
        => conversions.GetDafnyTypeText(type, location) != conversions.GetDafnyTypeText(implementedType, location) &&
           (conversions.HasDifferentNestedAnnotations(type, implementedType, location)
                           ? throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The method {method.ToDisplayString()} has the type {type.ToDisplayString()}, which differs from {implementedType.ToDisplayString()} in the method it overrides or implements, in the nullable annotations of its type arguments or elements.", location)
                           : true);

    // An ordinary method, a set accessor, or a get accessor, unless it is a virtual or overriding pure getter.
    private bool IsDispatchedKind(IMethodSymbol method)
        => method.MethodKind == MethodKind.Ordinary ||
           (method.MethodKind == MethodKind.PropertySet && !method.IsInitOnly) ||
           (method.MethodKind == MethodKind.PropertyGet && (!(method.IsVirtual || method.IsOverride) || !analysis.IsPureGetter(method)));

    private bool HasContractClauses(IMethodSymbol method)
    {
        DafnyWriter Clauses = new();

        contracts.WriteRequiresClauses(Clauses, method);
        contracts.WriteEnsuresClauses(Clauses, method, analysis.CanThrow(method));
        return !Clauses.IsEmpty;
    }
}
