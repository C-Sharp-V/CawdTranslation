namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Gives the Dafny names of the symbols of a translation, and records them in the table of identifiers.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
internal sealed class DafnyNames(FrameworkDescription framework) : IDisposable
{
    private readonly NameTable Table = new();

    // The documentation comment IDs of the members without source whose names are written in translated code.
    private readonly HashSet<string> UsedMemberSet = new(StringComparer.Ordinal);

    // Whether a declaration is only checked, so that the names it contains are not uses.
    private bool IsCheckingDeclaration;

    // The type parameters of the code member that replace those of the synthetic method of a condition.
    private readonly Dictionary<ITypeParameterSymbol, ITypeParameterSymbol> TypeParameterSubstitutionTable = new(SymbolEqualityComparer.Default);

    // The implementation method of the extension member being written, whose first parameter is the receiver of the block.
    private IMethodSymbol? CurrentExtensionImplementation;

    /// <summary>
    /// Gets the name of an identifier, and records it in the table of identifiers.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <param name="fullIdentifier">The fully prefixed form of the identifier.</param>
    /// <param name="source">The C# identifier.</param>
    /// <param name="location">The location of the identifier, reported if its name collides with that of another identifier.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetName(IdentifierKind kind, string fullIdentifier, string source, Location location)
        => Table.TryAdd(kind, fullIdentifier, source, location, out string Name, out Unsupported Feature) ? Name : throw new UnsupportedException(Feature);

    /// <summary>
    /// Gets the name of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="kind">The kind of name, such as <see cref="IdentifierKind.Trait"/> for the trait of a class.</param>
    /// <param name="location">The location of the reference to the type.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetTypeName(INamedTypeSymbol type, IdentifierKind kind, Location location)
        => GetName(kind, Identifiers.GetTypeId(type), type.Name, location);

    /// <summary>
    /// Gets the name of a field: a field, the backing field of an auto-property, named after the documentation comment ID of the property, or the field of a captured parameter, named after the parameter.
    /// </summary>
    /// <param name="member">The field, the property or the parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetFieldName(ISymbol member)
        => member is IParameterSymbol Parameter
            ? GetName(IdentifierKind.Field, Identifiers.GetLocalId(Identifiers.GetMemberId(Parameter.ContainingSymbol), Parameter.Name), Parameter.Name, DeclarationRules.GetLocation(Parameter))
            : GetName(IdentifierKind.Field, Identifiers.GetMemberId(member), member.Name, DeclarationRules.GetLocation(member));

    /// <summary>
    /// Gets the name of a parameter of a method or a constructor: the hash of the documentation comment ID of the method, followed by its name.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetParameterName(IParameterSymbol parameter)
    {
        // The receiver of an extension block is the first parameter of the implementation method of the member being written.
        IParameterSymbol Named = parameter.ContainingSymbol is INamedTypeSymbol { IsExtension: true } ? GetImplementationReceiver(parameter) : parameter;

        return GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(DeclarationRules.GetContainerId(Named.ContainingSymbol), Named.Name), Named.Name, DeclarationRules.GetLocation(parameter));
    }

    /// <summary>
    /// Gets the name of the incoming value of a <see langword="ref"/> parameter: the hash of the parameter, with the <c>o_</c> prefix.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetIncomingName(IParameterSymbol parameter)
        => GetName(IdentifierKind.IncomingValue, Identifiers.GetLocalId(DeclarationRules.GetContainerId(parameter.ContainingSymbol), parameter.Name), parameter.Name, DeclarationRules.GetLocation(parameter));

    /// <summary>
    /// Gets the name of a local variable: the hash of the documentation comment ID of the member that contains it, followed by its name.
    /// </summary>
    /// <param name="local">The local variable.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetLocalName(ILocalSymbol local)
        => GetName(IdentifierKind.Variable, Identifiers.GetLocalId(DeclarationRules.GetContainerId(local.ContainingSymbol), local.Name), local.Name, DeclarationRules.GetLocation(local));

    /// <summary>
    /// Gets the name of a local variable or a parameter.
    /// </summary>
    /// <param name="variable">The local variable or the parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetVariableName(ISymbol variable)
        => variable is ILocalSymbol Local ? GetLocalName(Local) : GetParameterName((IParameterSymbol)variable);

    /// <summary>
    /// Gets the name of a local function.
    /// </summary>
    /// <param name="localFunction">The local function.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetLocalFunctionName(IMethodSymbol localFunction)
        => GetName(IdentifierKind.Method, DeclarationRules.GetContainerId(localFunction), localFunction.Name, DeclarationRules.GetLocation(localFunction));

    /// <summary>
    /// Gets the name of the body method of a constructor of a base class.
    /// </summary>
    /// <param name="baseConstructor">The constructor.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetBaseConstructorName(IMethodSymbol baseConstructor)
        => GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(baseConstructor), baseConstructor.ContainingType.Name, Location.None);

    /// <summary>
    /// Gets the Dafny name of a method, a constructor or an accessor of a type declared in the framework, as the translated code refers to it.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The member has no single root method, or the name collides with that of another identifier.</exception>
    public string GetFrameworkMemberName(IMethodSymbol method)
        => method.MethodKind == MethodKind.Constructor
            ? GetConstructorName(method, Location.None)
            : GetName(IdentifierKind.Method, GetMethodSignature(method.OriginalDefinition), method.Name, Location.None);

    /// <summary>
    /// Gets the Dafny names of the declarations of a type declared in the framework, as the translated code refers to them: the trait and the class of a class,
    /// the trait of an interface, the datatype of a structure, or the fixed name of a type such as <c>int32</c> for <see cref="int"/>, and
    /// <c>FloatValue</c>, the datatype that declares the members of <see cref="float"/> and <see cref="double"/>, and <c>rational</c> and <c>integer</c>, the
    /// newtypes that declare the members of <c>mpq_t</c> and <c>mpz_t</c> of MpfrDotNet.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedException">A name collides with that of another identifier.</exception>
    public ImmutableArray<string> GetFrameworkTypeNames(INamedTypeSymbol type)
    {
        ArgumentNullException.ThrowIfNull(type);

        INamedTypeSymbol Type = type.OriginalDefinition;

        return TypeRules.SpecialTypeNameTable.TryGetValue(Type.SpecialType, out string? SpecialName) ? [SpecialName] :
               Type.SpecialType is SpecialType.System_Single or SpecialType.System_Double ? [TypeRules.FloatValueName] :
               TypeRules.ExternalValueTypeNameTable.TryGetValue(Identifiers.GetTypeId(Type), out string? ExternalName) ? [ExternalName] :
               Type.TypeKind == TypeKind.Interface ? [GetTypeName(Type, IdentifierKind.Interface, Location.None)] :
               Type.TypeKind == TypeKind.Struct ? [GetTypeName(Type, IdentifierKind.Datatype, Location.None)] :
               [GetTypeName(Type, IdentifierKind.Trait, Location.None), GetTypeName(Type, IdentifierKind.Class, Location.None)];
    }

    /// <summary>
    /// Gets the name of a type parameter.
    /// </summary>
    /// <param name="typeParameter">The type parameter.</param>
    /// <param name="location">The location of the reference to the type parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The type parameter has no single identifier, or the name collides with that of another identifier.</exception>
    public string GetTypeParameterName(ITypeParameterSymbol typeParameter, Location location)
    {
        ITypeParameterSymbol Named = ToImplementationTypeParameter(typeParameter);

        return Identifiers.TryGetTypeParameterId(Named, framework, out string Id, out Unsupported Feature)
            ? GetName(IdentifierKind.TypeParameter, Id, Named.Name, location)
            : throw new UnsupportedException(Feature);
    }

    /// <summary>
    /// Gets the name of the nullable form of a type parameter of a method: the hash of the identifier of the type parameter followed by <c>?</c>, with the
    /// <c>g_</c> prefix.
    /// </summary>
    /// <param name="typeParameter">The type parameter.</param>
    /// <param name="location">The location of the reference to the type parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The type parameter has no single identifier, or the name collides with that of another identifier.</exception>
    public string GetNullableFormName(ITypeParameterSymbol typeParameter, Location location)
    {
        ITypeParameterSymbol Named = ToImplementationTypeParameter(typeParameter);

        return Identifiers.TryGetTypeParameterId(Named, framework, out string Id, out Unsupported Feature)
            ? GetName(IdentifierKind.TypeParameter, $"{Id}?", $"{Named.Name}?", location)
            : throw new UnsupportedException(Feature);
    }

    /// <summary>
    /// Gets the name of the nullable form of a type parameter of a type, in a method: the hash of the signature of the root method, followed by <c>/</c> and
    /// the identifier of the type parameter, followed by <c>?</c>, with the <c>g_</c> prefix.
    /// </summary>
    /// <param name="root">The root method.</param>
    /// <param name="typeParameter">The type parameter.</param>
    /// <param name="location">The location of the reference to the type parameter.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The type parameter has no single identifier, or the name collides with that of another identifier.</exception>
    public string GetTypeNullableFormName(IMethodSymbol root, ITypeParameterSymbol typeParameter, Location location)
        => Identifiers.TryGetTypeParameterId(typeParameter, framework, out string Id, out Unsupported Feature)
            ? GetName(IdentifierKind.TypeParameter, $"{Identifiers.GetRootSignature(root, framework)}/{Id}?", $"{typeParameter.Name}?", location)
            : throw new UnsupportedException(Feature);

    /// <summary>
    /// Gets the number of members without source that translated code uses.
    /// </summary>
    public int UsedMemberCount
        => UsedMemberSet.Count;

    /// <summary>
    /// Gets whether translated code uses a member without source.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns><see langword="true"/> if the member is used; otherwise, <see langword="false"/>.</returns>
    public bool IsUsed(IMethodSymbol method)
        => UsedMemberSet.Contains(Identifiers.GetMemberId(method));

    /// <summary>
    /// Records the use of a method, a constructor or an accessor. A member of a type with source also uses the members without source that it overrides or implements, directly or through other members.
    /// </summary>
    /// <param name="method">The member.</param>
    public void RecordUse(IMethodSymbol method)
    {
        if (IsCheckingDeclaration)
            return;

        if (method.ContainingType.DeclaringSyntaxReferences.IsEmpty)
            _ = UsedMemberSet.Add(Identifiers.GetMemberId(method));
        else
            foreach (IMethodSymbol Followed in Identifiers.GetFollowedMethods(method.OriginalDefinition, framework))
                RecordUse(Followed);
    }

    /// <summary>
    /// Checks that a declaration can be generated, without recording the members that it names as used.
    /// </summary>
    /// <param name="check">The check.</param>
    public void CheckDeclaration(Action check)
    {
        bool WasCheckingDeclaration = IsCheckingDeclaration;
        IsCheckingDeclaration = true;

        try
        {
            check();
        }
        finally
        {
            IsCheckingDeclaration = WasCheckingDeclaration;
        }
    }

    /// <summary>
    /// Gets the name of a constructor, and records its use.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="location">The location of the reference to the constructor.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetConstructorName(IMethodSymbol constructor, Location location)
    {
        RecordUse(constructor);
        return GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(constructor.OriginalDefinition), constructor.ContainingType.Name, location);
    }

    /// <summary>
    /// Gets the name of a static method that is its own root method, such as the implementation method of an extension member, and records its use.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="name">The C# name of the member that the method represents.</param>
    /// <param name="location">The location of the reference to the method.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetStaticMethodName(IMethodSymbol method, string name, Location location)
    {
        RecordUse(method);
        return GetName(IdentifierKind.Method, Identifiers.GetSignature(method), name, location);
    }

    /// <summary>
    /// Gets the fully prefixed form of a method or an accessor, which gives its name, and records its use: the signature of its root method (see <see cref="Identifiers.GetRootSignature"/>).
    /// </summary>
    /// <param name="method">The method.</param>
    /// <exception cref="UnsupportedException">The method has no single root method.</exception>
    public string GetMethodSignature(IMethodSymbol method)
    {
        RecordUse(method);
        return Identifiers.GetRootSignature(GetRootMethod(method), framework);
    }

    /// <summary>
    /// Gets the root method of a method, whose signature gives its name.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <exception cref="UnsupportedException">The method has no single root method.</exception>
    public IMethodSymbol GetRootMethod(IMethodSymbol method)
        => Identifiers.TryGetRootMethod(method, framework, out IMethodSymbol Root, out Unsupported Feature) ? Root : throw new UnsupportedException(Feature);

    /// <summary>
    /// Gets the parameter that represents the receiver of an extension block: the first parameter of the implementation method of the member being written.
    /// </summary>
    /// <param name="receiver">The receiver.</param>
    /// <returns>The parameter, or the receiver itself if no member with a receiver is being written.</returns>
    public IParameterSymbol GetImplementationReceiver(IParameterSymbol receiver)
        => CurrentExtensionImplementation is IMethodSymbol { Parameters.IsEmpty: false } Implementation ? Implementation.Parameters[0] : receiver;

    /// <summary>
    /// Gets the type parameter that represents another one. The type parameters of an extension block, and those of its members, are the type parameters of the
    /// implementation methods, those of the block first. The type parameters of the block are those of the implementation method of the member being written.
    /// </summary>
    /// <param name="typeParameter">The type parameter.</param>
    /// <returns>The type parameter that represents it, or the type parameter itself.</returns>
    public ITypeParameterSymbol ToImplementationTypeParameter(ITypeParameterSymbol typeParameter)
        => TypeParameterSubstitutionTable.TryGetValue(typeParameter, out ITypeParameterSymbol? Substitute) ? Substitute :
           typeParameter.ContainingSymbol is INamedTypeSymbol { IsExtension: true } && CurrentExtensionImplementation is IMethodSymbol Current ? Current.TypeParameters[typeParameter.Ordinal] :
           typeParameter.DeclaringMethod is IMethodSymbol { ContainingType: { IsExtension: true } Block } Member && Member.OriginalDefinition.AssociatedExtensionImplementation is IMethodSymbol Implementation ? Implementation.TypeParameters[Block.TypeParameters.Length + typeParameter.Ordinal] :
           typeParameter;

    /// <summary>
    /// Writes a member of an extension block as its implementation method.
    /// </summary>
    /// <param name="implementation">The implementation method.</param>
    /// <param name="write">Writes the member.</param>
    public void WithExtensionImplementation(IMethodSymbol implementation, Action write)
    {
        IMethodSymbol? Previous = CurrentExtensionImplementation;
        CurrentExtensionImplementation = implementation;

        try
        {
            write();
        }
        finally
        {
            CurrentExtensionImplementation = Previous;
        }
    }

    /// <summary>
    /// Replaces a type parameter of the synthetic method of a condition, until <see cref="RemoveSubstitution"/> is called.
    /// </summary>
    /// <param name="synthetic">The type parameter of the synthetic method.</param>
    /// <param name="typeParameter">The type parameter of the code member.</param>
    public void Substitute(ITypeParameterSymbol synthetic, ITypeParameterSymbol typeParameter)
        => TypeParameterSubstitutionTable[synthetic] = typeParameter;

    /// <summary>
    /// Ends the replacement of a type parameter of the synthetic method of a condition.
    /// </summary>
    /// <param name="synthetic">The type parameter of the synthetic method.</param>
    public void RemoveSubstitution(ITypeParameterSymbol synthetic)
        => _ = TypeParameterSubstitutionTable.Remove(synthetic);

    /// <summary>
    /// Gets the content of the table of identifiers.
    /// </summary>
    /// <returns>The table, whose keys are the names and whose values are the identifiers they come from.</returns>
    public ImmutableDictionary<string, CSharpIdentifier> ToImmutable()
        => Table.ToImmutable();

    /// <inheritdoc/>
    public void Dispose()
        => Table.Dispose();
}
