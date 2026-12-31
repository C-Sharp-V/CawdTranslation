namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;

/// <summary>
/// Generates the declarations, without body, of the types and members whose code is not translated: those of the framework, of external assemblies and of code generators (see the Generated Declarations section of the framework specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The excluded code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="catalog">The contracts of the catalog.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="methodParts">Translates the parts of methods.</param>
/// <param name="catalogClauses">Translates the conditions of the catalog to clauses.</param>
internal sealed class GeneratedDeclarationWriter(FrameworkDescription framework, ExternalTypes externals, ExcludedCode excluded, DafnyNames names, CatalogContracts catalog, MethodAnalysis analysis, TypeWriter types, ErrorRecovery recovery, DependencyTracker dependencies, ContractWriter contracts, MethodPartWriter methodParts, CatalogClauseWriter catalogClauses)
{
    private const string FrameClauseLine = "modifies (iset o: object {:nowarn} | true)";

    // The feature that prevents the generation of each member, or null for a member whose declaration can be generated.
    private readonly Dictionary<IMethodSymbol, Unsupported?> GeneratedMemberTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the feature that prevents the generation of the declaration of a member. The declaration is generated once, only to check it and that each of its dependencies is resolved. They are required when the declaration is written.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns>The unsupported feature, or <see langword="null"/> if the declaration can be generated.</returns>
    public Unsupported? GetDeclarationFailure(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (GeneratedMemberTable.TryGetValue(Method, out Unsupported? Cached))
            return Cached;

        List<INamedTypeSymbol> DependencyList = [];
        Unsupported? Failure = null;

        try
        {
            names.CheckDeclaration(() => dependencies.RunDeferred(DependencyList, () => recovery.RunTentatively(() => WriteGeneratedMethod(new DafnyWriter(), Method, Identifiers.GetFirstDeclaration(Method, framework), isRedeclaration: false, isSignatureOnly: true))));

            if (DependencyList.FirstOrDefault(p => !externals.IsResolvedType(p)) is INamedTypeSymbol Unresolved)
                throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {Unresolved.ToDisplayString()} has no source, and is not declared in the CAWD framework.", Location.None);
        }
        catch (UnsupportedException args)
        {
            Failure = args.Feature;
        }

        GeneratedMemberTable[Method] = Failure;
        return Failure;
    }

    /// <summary>
    /// Writes the trait of a class, or of an interface, with the declarations of its members: <c>trait &lt;&lt;#name&gt;&gt;&lt;&lt;typeParameters&gt;&gt;
    /// extends object, &lt;&lt;bases&gt;&gt; { &lt;&lt;methods&gt;&gt; }</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="name">The name of the trait.</param>
    /// <param name="bases">The base class and the interfaces that the trait extends.</param>
    /// <param name="isDeclared">Whether a member of the type is declared.</param>
    public void WriteGeneratedTrait(DafnyWriter writer, INamedTypeSymbol type, string name, IEnumerable<INamedTypeSymbol> bases, Func<IMethodSymbol, bool> isDeclared)
    {
        writer.WriteText($"trait {name}", Counterpart.Approximate);
        WriteGeneratedTypeParameters(writer, [.. TypeRules.GetAllTypeParameters(type)]);
        writer.WriteText(" extends object", Counterpart.Approximate);

        foreach (INamedTypeSymbol Base in bases)
        {
            writer.WriteText(", ", Counterpart.Approximate);
            types.WriteTraitType(writer, Base.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Counterpart.Approximate, Location.None);
        }

        writer.WriteLine();
        writer.Write("{", Counterpart.Approximate);
        writer.WriteLine();
        writer.Indent();

        foreach (IMethodSymbol Method in GetSortedMembers(type).Concat(GetExtensionMembers(type)).Where(p => p.MethodKind != MethodKind.Constructor && isDeclared(p)))
            WriteGeneratedMethod(writer, Method, Identifiers.GetFirstDeclaration(Method, framework), isRedeclaration: false);

        writer.Unindent();
        writer.Write("}", Counterpart.Approximate);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the class of a class that is neither abstract nor static, with its constructors, and the redeclaration, with the <c>{:axiom}</c> attribute, of each
    /// instance method without body of its trait and of the inherited traits, once per name.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="name">The name of the class.</param>
    /// <param name="traitName">The name of its trait.</param>
    /// <param name="inheritedTypes">The base classes and the interfaces whose traits the trait extends, directly or indirectly.</param>
    /// <param name="isDeclared">Whether a member of the type is declared.</param>
    /// <param name="isInheritedWithoutBody">Whether a member of an inherited type is declared without body.</param>
    public void WriteGeneratedClass(DafnyWriter writer, INamedTypeSymbol type, string name, string traitName, IEnumerable<INamedTypeSymbol> inheritedTypes, Func<IMethodSymbol, bool> isDeclared, Func<IMethodSymbol, bool> isInheritedWithoutBody)
    {
        writer.WriteText($"class {name}", Counterpart.Approximate);
        WriteGeneratedTypeParameters(writer, [.. TypeRules.GetAllTypeParameters(type)]);
        writer.WriteText($" extends {traitName}", Counterpart.Approximate);
        types.WriteOwnTypeArguments(writer, type, Counterpart.Approximate);
        writer.WriteLine();
        writer.Write("{", Counterpart.Approximate);
        writer.WriteLine();
        writer.Indent();

        foreach (IMethodSymbol Constructor in GetSortedMembers(type).Where(p => p.MethodKind == MethodKind.Constructor && isDeclared(p)))
            WriteGeneratedMethod(writer, Constructor, Constructor, isRedeclaration: false);

        HashSet<string> RedeclaredSet = new(StringComparer.Ordinal);
        IEnumerable<IMethodSymbol> OwnMethods = GetSortedMembers(type).Where(p => !p.IsStatic && p.MethodKind != MethodKind.Constructor && isDeclared(p));
        IEnumerable<IMethodSymbol> InheritedMethods = inheritedTypes.SelectMany(GetSortedMembers).Where(p => !p.IsStatic && p.MethodKind != MethodKind.Constructor && isInheritedWithoutBody(p));

        foreach (IMethodSymbol Method in OwnMethods.Concat(InheritedMethods))
            if (RedeclaredSet.Add(names.GetName(IdentifierKind.Method, names.GetMethodSignature(Method.OriginalDefinition), Method.Name, Location.None)))
                WriteGeneratedMethod(writer, Method, Identifiers.GetFirstDeclaration(Method, framework), isRedeclaration: true);

        writer.Unindent();
        writer.Write("}", Counterpart.Approximate);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the generated declaration of a method, a constructor or an accessor, without body: the frame clause, the clauses of its contract, and the
    /// <c>{:axiom}</c> attribute on a Dafny constructor and on the redeclaration of an inherited method in a class.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member, which gives the names and the contract, constructed with the type arguments of the type that inherits it.</param>
    /// <param name="signature">The same member, as a member of the type that inherits it, which gives the types.</param>
    /// <param name="isRedeclaration">Whether the declaration is the redeclaration of an inherited method in a class.</param>
    /// <param name="isSignatureOnly">Whether the declaration is only checked: a condition of the catalog that cannot be translated never prevents the declaration of its member.</param>
    /// <exception cref="UnsupportedException">The member is an operator, a conversion or an explicit interface implementation, or a type of its signature is
    /// not supported.</exception>
    public void WriteGeneratedMethod(DafnyWriter writer, IMethodSymbol member, IMethodSymbol signature, bool isRedeclaration, bool isSignatureOnly = false)
    {
        IMethodSymbol Method = member.OriginalDefinition;

        CheckGeneratedMethodKind(Method);

        // A getter of an external type is assumed to have no effect, and is declared as a function.
        if (DeclarationRules.IsExtensionMember(Method))
            WriteGeneratedExtensionMember(writer, Method);
        else if (framework.IsFunction(Method, out _))
            WriteFrameworkFunction(writer, Method, isSignatureOnly ? CatalogClauses.Empty : GetCatalogClauses(member, signature, isThrowing: false));
        else if (analysis.IsExternalGetterAccessor(Method))
            WriteExternalGetterFunction(writer, Method, signature, isRedeclaration, isSignatureOnly ? CatalogClauses.Empty : GetCatalogClauses(member, signature, isThrowing: false));
        else
            WriteGeneratedMethodOrConstructor(writer, member, signature, isRedeclaration, isSignatureOnly);
    }

    private void WriteGeneratedMethodOrConstructor(DafnyWriter writer, IMethodSymbol member, IMethodSymbol signature, bool isRedeclaration, bool isSignatureOnly)
    {
        IMethodSymbol Method = member.OriginalDefinition;
        bool IsConstructor = Method.MethodKind == MethodKind.Constructor;
        bool IsThrowing = !IsConstructor && CanGeneratedMethodThrow(Method);
        CatalogClauses Clauses = isSignatureOnly || excluded.IsExcludedMember(Method) ? CatalogClauses.Empty : GetCatalogClauses(member, signature, IsThrowing);

        if (IsConstructor)
            WriteGeneratedConstructorName(writer, Method, isRedeclaration);
        else
            WriteGeneratedMethodName(writer, Method, isRedeclaration, !Clauses.Ensures.IsEmpty);

        if (excluded.IsExcludedMember(Method))
            CheckInterfaceSequences(Method);

        WriteGeneratedTypeParameters(writer, Method.TypeParameters, IsConstructor ? null : analysis.GetNullableForms(Method, Location.None));
        types.WithNullableFormContext(signature, p =>
        {
            WriteGeneratedParameters(writer, Method, p);

            if (IsConstructor)
                WriteGeneratedConstructorReturns(writer, Method.ContainingType);
            else
                methodParts.WriteReturns(writer, TypeRules.GetResultType(p), DeclarationRules.GetReferenceParameters(p), Counterpart.Approximate, Location.None, IsThrowing);
        });

        writer.WriteLine();

        // The contracts of an unverified member are trusted: its preconditions are checked at each call, and its postconditions assumed.
        if (excluded.IsTrustedUnverifiedMember(Method))
        {
            contracts.WriteFrameWithContracts(writer, Method, Counterpart.Approximate, IsThrowing);
            return;
        }

        WriteClauses(writer, Clauses.Requires);
        WriteClauses(writer, [FrameClauseLine]);
        WriteClauses(writer, Clauses.Ensures);
    }

    private bool CanGeneratedMethodThrow(IMethodSymbol method)
        => excluded.IsExcludedMember(method) ? analysis.CanThrow(method) : catalog.FrameworkMethodCanThrow(method);

    private static void CheckGeneratedMethodKind(IMethodSymbol method)
    {
        if (method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion)
            throw UnsupportedException.Create(UnsupportedCode.UserDefinedOperator, $"The user-defined operator {method.ToDisplayString()} is not supported.", Location.None);

        if (method.MethodKind == MethodKind.ExplicitInterfaceImplementation)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {method.ToDisplayString()} is not supported.", Location.None);
    }

    // The constructor of a structure is a static method that returns the value.
    private void WriteGeneratedConstructorName(DafnyWriter writer, IMethodSymbol constructor, bool isRedeclaration)
    {
        string Name = names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(constructor), constructor.ContainingType.Name, Location.None);

        if (constructor.ContainingType.TypeKind == TypeKind.Struct)
            writer.WriteText(isRedeclaration ? $"static method {{:axiom}} {Name}" : $"static method {Name}", Counterpart.Approximate);
        else
            writer.WriteText($"constructor {{:axiom}} {Name}", Counterpart.Approximate);
    }

    private void WriteGeneratedConstructorReturns(DafnyWriter writer, INamedTypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Struct)
            return;

        writer.WriteText($" returns ({ContractConditions.ResultKeyword}: ", Counterpart.Approximate);
        writer.Write(names.GetTypeName(type, IdentifierKind.Datatype, Location.None), Counterpart.Approximate);
        types.WriteOwnTypeArguments(writer, type, Counterpart.Approximate);
        writer.Write(")", Counterpart.Approximate);
    }

    // A static method without body that has postconditions, which are trusted, is an axiom.
    private void WriteGeneratedMethodName(DafnyWriter writer, IMethodSymbol method, bool isRedeclaration, bool hasPostcondition)
    {
        string Name = names.GetName(IdentifierKind.Method, names.GetMethodSignature(method), method.Name, Location.None);
        bool IsAxiom = isRedeclaration || (method.IsStatic && (excluded.IsTrustedUnverifiedMember(method) || hasPostcondition));

        writer.WriteText(method.IsStatic ? "static method " : "method ", Counterpart.Approximate);
        writer.WriteText(IsAxiom ? $"{{:axiom}} {Name}" : Name, Counterpart.Approximate);
    }

    // A generated or unverified member of an extension block is declared as its implementation method, a static method of the static class. Its contracts are
    // those of the member.
    private void WriteGeneratedExtensionMember(DafnyWriter writer, IMethodSymbol member)
    {
        SupportRules.CheckExtensionBlock(member.ContainingType);

        IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(member);

        CheckInterfaceSequences(Implementation);

        bool IsThrowing = analysis.CanThrow(member);
        bool IsTrusted = excluded.IsTrustedUnverifiedMember(member);

        names.WithExtensionImplementation(Implementation, () =>
        {
            writer.WriteText(IsTrusted ? "static method {:axiom} " : "static method ", Counterpart.Approximate);
            writer.WriteText(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Implementation), member.Name, Location.None), Counterpart.Approximate);
            WriteGeneratedTypeParameters(writer, Implementation.TypeParameters);
            WriteGeneratedParameters(writer, Implementation, Implementation);
            methodParts.WriteReturns(writer, TypeRules.GetResultType(Implementation), DeclarationRules.GetReferenceParameters(Implementation), Counterpart.Approximate, Location.None, IsThrowing);
            writer.WriteLine();

            if (IsTrusted)
                contracts.WriteFrameWithContracts(writer, member, Counterpart.Approximate, IsThrowing);
            else
                WriteClauses(writer, [FrameClauseLine]);
        });
    }

    // The clauses of the member, with the names of the declaration and the type arguments of the type that inherits it. The types that they use are required.
    private CatalogClauses GetCatalogClauses(IMethodSymbol member, IMethodSymbol signature, bool isThrowing)
    {
        IMethodSymbol Definition = member.OriginalDefinition;
        CatalogClauses Clauses = catalogClauses.GetClauses(Definition, SymbolEqualityComparer.Default.Equals(member, Definition) ? signature : Identifiers.GetFirstDeclaration(Definition, framework), isThrowing);

        foreach (INamedTypeSymbol Dependency in Clauses.Dependencies)
            dependencies.RequireType(Dependency);

        return catalogClauses.ReplaceNames(Clauses, member, Definition);
    }

    private static void WriteClauses(DafnyWriter writer, IEnumerable<string> clauses)
    {
        writer.Indent();

        foreach (string Clause in clauses)
        {
            writer.WriteText(Clause, Counterpart.Approximate);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    /// <summary>
    /// Gets the clauses that the contract catalog gives to the declaration of a member, and its conditions that give none.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns>The clauses.</returns>
    public CatalogClauses GetMemberClauses(IMethodSymbol method)
        => catalogClauses.GetClauses(method, Identifiers.GetFirstDeclaration(method, framework), method.MethodKind != MethodKind.Constructor && !analysis.IsExternalGetterAccessor(method) && catalog.FrameworkMethodCanThrow(method));

    /// <summary>
    /// Gets the methods of a type, in the ordinal order of their documentation comment IDs, so that the output is deterministic.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The methods.</returns>
    public static IEnumerable<IMethodSymbol> GetSortedMembers(INamedTypeSymbol type)
        => type.GetMembers().OfType<IMethodSymbol>().OrderBy(p => p.OriginalDefinition.GetDocumentationCommentId() ?? p.Name, StringComparer.Ordinal);

    // The members of the extension blocks of a static class, except the guard polyfills, whose calls are translated as calls of the .NET methods.
    private static IEnumerable<IMethodSymbol> GetExtensionMembers(INamedTypeSymbol type)
        => type.GetTypeMembers().Where(p => p.IsExtension).SelectMany(GetSortedMembers).Where(p => !GuardRules.IsGuardPolyfill(p));

    /// <summary>
    /// Writes type parameters in angle brackets, without bounds, followed by the nullable forms of a method, if any, or nothing.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="typeParameters">The type parameters.</param>
    /// <param name="nullableForms">The nullable forms, if any.</param>
    /// <remarks>
    /// &lt;&lt;#T1&gt;&gt;, ..., &lt;&lt;#TN&gt;&gt; in angle brackets, without bounds, followed by the nullable forms of a method, if any, or nothing.
    /// </remarks>
    public void WriteGeneratedTypeParameters(DafnyWriter writer, ImmutableArray<ITypeParameterSymbol> typeParameters, List<NullableForm>? nullableForms = null)
    {
        if (typeParameters.IsEmpty && (nullableForms is null || nullableForms.Count == 0))
            return;

        IEnumerable<string> ParameterNames = typeParameters.Select(p => names.GetTypeParameterName(p, Location.None)).Concat((nullableForms ?? []).Select(p => p.Name));

        writer.WriteText($"<{string.Join(", ", ParameterNames)}>", Counterpart.Approximate);
    }

    // static function {:axiom} <<#name>>(<<parameters>>): (result: <<type>>), for a framework function that the model of its static class doesn't declare. Its
    // postconditions are trusted.
    private void WriteFrameworkFunction(DafnyWriter writer, IMethodSymbol method, CatalogClauses clauses)
    {
        writer.WriteText($"static function {{:axiom}} {names.GetName(IdentifierKind.Method, names.GetMethodSignature(method), method.Name, Location.None)}", Counterpart.Approximate);
        WriteGeneratedParameters(writer, method, method);
        writer.WriteText($": ({ContractConditions.ResultKeyword}: ", Counterpart.Approximate);
        types.WriteType(writer, method.ReturnType, Counterpart.Approximate, Location.None);
        writer.Write(")", Counterpart.Approximate);
        writer.WriteLine();
        WriteClauses(writer, clauses.Requires);
        WriteClauses(writer, clauses.Ensures);
    }

    // function <<#name>>(): <<type>> in a trait, function {:axiom} for a redeclaration in a class and in a datatype, and static function {:axiom} for a static
    // property, followed by reads * unless the getter reads no mutable state.
    private void WriteExternalGetterFunction(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature, bool isRedeclaration, CatalogClauses clauses)
    {
        string Name = names.GetName(IdentifierKind.Method, names.GetMethodSignature(method), method.Name, Location.None);
        bool IsAxiom = isRedeclaration || method.IsStatic || method.ContainingType.TypeKind == TypeKind.Struct;

        writer.WriteText(method.IsStatic ? "static function " : "function ", Counterpart.Approximate);
        writer.WriteText(IsAxiom ? $"{{:axiom}} {Name}(): " : $"{Name}(): ", Counterpart.Approximate);
        types.WriteType(writer, signature.ReturnType, Counterpart.Approximate, Location.None);
        writer.WriteLine();
        WriteClauses(writer, clauses.Requires);

        if (!MethodAnalysis.IsStateFreeAccessor(method))
            WriteClauses(writer, ["reads *"]);

        WriteClauses(writer, clauses.Ensures);
    }

    // The parameters, named after those of the member, with the types of its signature in the inheriting type. An out parameter is left out, and a ref
    // parameter has the name of its incoming value.
    private void WriteGeneratedParameters(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature)
    {
        bool IsFirst = true;

        writer.Write("(", Counterpart.Approximate);

        for (int i = 0; i < method.Parameters.Length; i++)
        {
            IParameterSymbol Parameter = method.Parameters[i];

            if (Parameter.IsParams && !TypeRules.IsSupportedParamsType(Parameter.Type))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The modifier of the parameter {Parameter.Name} is not supported.", Location.None);

            if (Parameter.RefKind == RefKind.Out)
                continue;

            if (!IsFirst)
                writer.WriteText(", ", Counterpart.Approximate);

            IsFirst = false;
            writer.WriteText($"{(Parameter.RefKind == RefKind.Ref ? names.GetIncomingName(Parameter) : names.GetParameterName(Parameter))}: ", Counterpart.Approximate);
            WriteGeneratedParameterType(writer, Parameter, signature.Parameters[i]);
        }

        writer.Write(")", Counterpart.Approximate);
    }

    // Translated code uses IEnumerable<T> only for sequence parameters. A generated or unverified member that uses it in another way is not declared, so that the
    // other members of its type can be used.
    private void CheckInterfaceSequences(IMethodSymbol method)
    {
        if (HasInterfaceSequence(method.ReturnType) || method.Parameters.Any(p => analysis.IsSequenceParameter(p) ? HasInterfaceSequenceArgument(p.Type) : HasInterfaceSequence(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The member {method.ToDisplayString()} has the type IEnumerable<T> other than for a sequence parameter.", Location.None);
    }

    private static bool HasInterfaceSequence(ITypeSymbol type)
        => type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T ||
           (type is IArrayTypeSymbol Array ? HasInterfaceSequence(Array.ElementType) : HasInterfaceSequenceArgument(type));

    private static bool HasInterfaceSequenceArgument(ITypeSymbol type)
        => type is INamedTypeSymbol Named && Named.TypeArguments.Any(HasInterfaceSequence);

    // A sequence parameter of a generated or unverified member has the type that it has in translated code, since the calls give a sequence.
    private void WriteGeneratedParameterType(DafnyWriter writer, IParameterSymbol parameter, IParameterSymbol signature)
    {
        if (!analysis.IsSequenceParameter(parameter) || signature.Type is not INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] })
        {
            types.WriteType(writer, signature.Type, Counterpart.Approximate, Location.None);
            return;
        }

        if (!analysis.IsSequenceParameter(signature.OriginalDefinition))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The parameter {parameter.Name} is not a sequence parameter in the method that {parameter.ContainingSymbol.ToDisplayString()} overrides or implements.", Location.None);

        types.WriteSequenceParameterType(writer, ElementType, Counterpart.Approximate, Location.None);
    }
}
