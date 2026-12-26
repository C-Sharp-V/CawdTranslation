namespace CSharpV.Cawd.Translation.Analysis;

using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Resolves the members that translated code uses: a member with source, a member declared in the framework, or a declared member of an external, generated or unverified type.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="generator">Tells whether the declaration of a member can be generated.</param>
internal sealed class MemberResolver(FrameworkDescription framework, SourceCompilations sources, ExternalTypes externals, ExcludedCode excluded, IDeclarationGenerator generator)
{
    /// <summary>
    /// Gets the member that the translation uses for a member: the member itself if it has a source or is declared, or the member of another compilation of the list that it represents.
    /// </summary>
    /// <param name="method">The member, as used.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The member has no source and is not declared.</exception>
    /// <remarks>
    /// A member without source is the member of another compilation of the list, or a member declared in the framework.
    /// </remarks>
    public IMethodSymbol ResolveMember(IMethodSymbol method, Location location)
    {
        IMethodSymbol Resolved = ResolveUncheckedMember(method, location);

        CheckDeclaredMember(Resolved, location);
        return Resolved;
    }

    /// <summary>
    /// Gets the member that the translation uses for a member, as <see cref="ResolveMember"/>, without the checks of a member that is not translated. An analysis
    /// uses it, so that these checks are made when the code is translated, and report the location of the use.
    /// </summary>
    /// <param name="method">The member, as used.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The member has no source and is not declared.</exception>
    public IMethodSymbol ResolveUncheckedMember(IMethodSymbol method, Location location)
        => externals.IsExternalExtensionMember(method, out IMethodSymbol? Implementation)
            ? ResolveExternalExtensionMember(method, Implementation, location)
            : ResolveOtherMemberSource(method, location);

    /// <summary>
    /// Checks that a field can be used: the fields of a generated or unverified type are not declared.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="location">The location reported if the field cannot be used.</param>
    /// <exception cref="UnsupportedException">The field is not declared.</exception>
    public void CheckDeclaredField(IFieldSymbol field, Location location)
    {
        if (excluded.IsExcludedType(field.ContainingType))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The field {field.ToDisplayString()} is {(excluded.IsGeneratedMember(field) ? "generated" : "unverified")} code, which is not declared.", location, field);
    }

    /// <summary>
    /// Checks that a member that is not translated can be used: a generated or unverified member must be declared, and an instance member
    /// of a generated, unverified or external structure can only be used if the structure is readonly.
    /// </summary>
    /// <param name="method">The member, resolved.</param>
    /// <param name="location">The location reported if the member cannot be used.</param>
    /// <exception cref="UnsupportedException">The member is not declared, or its structure is not readonly.</exception>
    public void CheckDeclaredMember(IMethodSymbol method, Location location)
    {
        INamedTypeSymbol Type = method.ContainingType;

        if (!method.IsStatic && Type is { TypeKind: TypeKind.Struct, IsReadOnly: false } && (excluded.IsExcludedType(Type) || externals.IsExternalType(Type.OriginalDefinition)))
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {Type.ToDisplayString()} is not readonly.", location);

        if (excluded.IsExcludedMember(method) && !IsDeclaredGeneratedMember(method.OriginalDefinition))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} is {(excluded.IsGeneratedMember(method) ? "generated" : "unverified")} code, which is not declared.", location, method);
    }

    /// <summary>
    /// Gets whether a method is a framework function: a method without source that the framework manifest lists as a Dafny function.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is a framework function; otherwise, <see langword="false"/>.</returns>
    public bool IsFrameworkFunction(IMethodSymbol method)
        => method.DeclaringSyntaxReferences.IsEmpty && framework.IsFunction(method.OriginalDefinition, out _);

    /// <summary>
    /// Gets whether a method, a constructor or an accessor of an external type is declared: a public member declared by the type itself, other than an accessor
    /// of an indexer, whose declaration can be generated, which excludes operators, conversions and explicit interface implementations.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    public bool IsDeclaredExternalMethod(IMethodSymbol method)
        => !DeclarationRules.IsExtensionMember(method) &&
           externals.IsExternalType(method.ContainingType.OriginalDefinition) &&
           IsGeneratedCandidate(method.OriginalDefinition, isCollection: false, isInternalVisible: false) &&
           generator.GetGenerationFailure(method) is null;

    /// <summary>
    /// Gets whether a generated member is declared: a member of a generated type that its declaration lists, or a method or an accessor of a type written by
    /// hand whose declaration can be generated.
    /// </summary>
    /// <param name="method">The generated member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    public bool IsDeclaredGeneratedMember(IMethodSymbol method)
        => excluded.IsExcludedType(method.ContainingType)
            ? IsDeclaredGeneratedMethod(method)
            : method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet && generator.GetGenerationFailure(method) is null;

    /// <summary>
    /// Gets whether a method, a constructor or an accessor of a generated type is declared: a member declared by the type itself, accessible to the code of its
    /// assembly, whose declaration can be generated.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    public bool IsDeclaredGeneratedMethod(IMethodSymbol method)
        => excluded.IsExcludedType(method.ContainingType) && IsGeneratedCandidate(method.OriginalDefinition, isCollection: false, isInternalVisible: true) && generator.GetGenerationFailure(method) is null;

    /// <summary>
    /// Gets whether a member of a type of a reference assembly is a candidate for a generated declaration: a public method, constructor or operator declared by
    /// the type itself, other than a method generated by the compiler with a name that cannot be referenced, except the clone method of a class record, which
    /// translates its with expressions, the implicit constructor of a class, or an accessor of a public property other than an indexer, or the set accessor of the indexer of a collection.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <param name="isCollection">Whether the type is a collection.</param>
    /// <param name="isInternalVisible">Whether an internal or protected internal member is a candidate, for a generated type of a compilation of the list.</param>
    /// <returns><see langword="true"/> if the member is a candidate; otherwise, <see langword="false"/>.</returns>
    public static bool IsGeneratedCandidate(IMethodSymbol method, bool isCollection, bool isInternalVisible)
        => IsCandidateAccessibility(method.DeclaredAccessibility, isInternalVisible) &&
           (!method.IsImplicitlyDeclared || DeclarationRules.IsImplicitClassConstructor(method)) &&
           ((method.MethodKind == MethodKind.Ordinary && method.CanBeReferencedByName) || MemberRules.IsRecordClone(method) || method.MethodKind == MethodKind.DelegateInvoke ||
            method.MethodKind is MethodKind.Constructor or MethodKind.UserDefinedOperator or MethodKind.Conversion or MethodKind.ExplicitInterfaceImplementation ||
            (method.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet && IsGeneratedAccessor(method, isCollection, isInternalVisible)));

    // The accessor of a public property other than an indexer, or the set accessor of the indexer of a collection.
    private static bool IsGeneratedAccessor(IMethodSymbol accessor, bool isCollection, bool isInternalVisible)
        => accessor.AssociatedSymbol is IPropertySymbol Property &&
           IsCandidateAccessibility(Property.DeclaredAccessibility, isInternalVisible) &&
           (!Property.IsIndexer || (isCollection && accessor.MethodKind == MethodKind.PropertySet));

    // An extension member of an external static class is not declared itself: its uses are calls of its implementation method, which must be declared.
    private IMethodSymbol ResolveExternalExtensionMember(IMethodSymbol member, IMethodSymbol implementation, Location location)
        => IsDeclaredExternalMethod(implementation)
            ? implementation
            : throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The extension member {member.ToDisplayString()} of the external type {implementation.ContainingType.ToDisplayString()} has an implementation method that is not declared.", location, member);

    private IMethodSymbol ResolveOtherMemberSource(IMethodSymbol method, Location location)
        => sources.IsOwnSource(method) || framework.IsDeclaredMethod(method.OriginalDefinition) || IsDeclaredExternalMethod(method)
            ? method
            : sources.TryResolve(method.ContainingType, out INamedTypeSymbol? SourceType) &&
              SourceType.GetMembers(method.Name).OfType<IMethodSymbol>().FirstOrDefault(p => Identifiers.GetMemberId(p) == Identifiers.GetMemberId(method.OriginalDefinition)) is IMethodSymbol Source
                ? Source
                : MemberRules.IsArrayMember(method)
                    ? throw UnsupportedException.Create(UnsupportedCode.UnsupportedArrayMember, $"The member {method.Name} of an array is not supported.", location)
                    : MemberRules.IsExternalValueMember(method)
                        ? throw MemberRules.CreateExternalValueMemberException(method, location)
                        : throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} has no source, and is not declared in the CAWD framework.", location, method);

    // A public member, or an internal or protected internal one if it is visible.
    private static bool IsCandidateAccessibility(Accessibility accessibility, bool isInternalVisible)
        => accessibility == Accessibility.Public || (isInternalVisible && accessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal);

    /// <summary>
    /// Gets the method of a call, resolved as specified in the Referenced Assemblies section of the specification, after the check of its receiver.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns>The method.</returns>
    /// <exception cref="UnsupportedException">The method is not found, or the receiver is not supported.</exception>
    public IMethodSymbol ResolveCalled(IInvocationOperation invocation)
    {
        SupportRules.CheckTypeParameterReceiver(invocation);
        return ResolveMember(invocation.TargetMethod, invocation.Syntax.GetLocation());
    }
}
