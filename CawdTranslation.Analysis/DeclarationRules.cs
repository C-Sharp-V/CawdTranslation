namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Reads the declarations of types and members from their symbols and their syntax.
/// </summary>
internal static class DeclarationRules
{
    /// <summary>
    /// Gets the location of a symbol in the source, or <see cref="Location.None"/> if it has no source.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The location.</returns>
    public static Location GetLocation(ISymbol symbol)
        => symbol.Locations.FirstOrDefault(p => p.IsInSource) ?? Location.None;

    /// <summary>
    /// Gets whether a type is embedded: a type with the <c>Microsoft.CodeAnalysis.EmbeddedAttribute</c> attribute, that class itself, or a type nested in an embedded type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is embedded; otherwise, <see langword="false"/>.</returns>
    public static bool IsEmbedded(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.ContainingType)
            if (AttributeRules.GetFullName(Current) == AttributeRules.EmbeddedAttributeName || Current.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == AttributeRules.EmbeddedAttributeName))
                return true;

        return false;
    }

    /// <summary>
    /// Gets the declarations of a type, one for each part of a partial type.
    /// </summary>
    /// <typeparam name="T">The kind of syntax node.</typeparam>
    /// <param name="type">The type.</param>
    public static List<T> GetDeclarations<T>(INamedTypeSymbol type)
        where T : SyntaxNode
        => [.. type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<T>()];

    /// <summary>
    /// Gets whether a property declaration is an auto-property: in a class, not abstract, and with accessors that have no body.
    /// </summary>
    /// <param name="syntax">The declaration of the property.</param>
    /// <returns><see langword="true"/> if the property is an auto-property; otherwise, <see langword="false"/>.</returns>
    public static bool IsAutoProperty(PropertyDeclarationSyntax syntax)
        => syntax.Parent is not InterfaceDeclarationSyntax &&
           !syntax.Modifiers.Any(SyntaxKind.AbstractKeyword) &&
           syntax.ExpressionBody is null &&
           syntax.AccessorList is AccessorListSyntax Accessors &&
           Accessors.Accessors.All(p => (p.Body is null && p.ExpressionBody is null) || (p.IsKind(SyntaxKind.InitAccessorDeclaration) && IsNormalizingInit(p)));

    /// <summary>
    /// Gets whether an <see langword="init"/> accessor only normalizes the value that it assigns to the property.
    /// </summary>
    /// <param name="accessor">The accessor.</param>
    /// <returns><see langword="true"/> if the accessor is a normalizing accessor; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A normalizing init accessor has the form init =&gt; field = &lt;&lt;normalization&gt;&gt;; or init { field = &lt;&lt;normalization&gt;&gt;; }.
    /// </remarks>
    public static bool IsNormalizingInit(AccessorDeclarationSyntax accessor)
    {
        ExpressionSyntax? Expression = accessor.ExpressionBody?.Expression ??
                                       (accessor.Body?.Statements is [ExpressionStatementSyntax Statement] ? Statement.Expression : null);

        return Expression is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: FieldExpressionSyntax };
    }

    /// <summary>
    /// Gets the property of a record declared by a parameter of its primary constructor.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The property, or <see langword="null"/> if the type is not a record or declares the property itself.</returns>
    public static IPropertySymbol? GetPositionalProperty(INamedTypeSymbol type, ParameterSyntax parameter)
        => type.IsRecord
            ? type.GetMembers(parameter.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault(p => p.DeclaringSyntaxReferences.Any(q => q.GetSyntax() == parameter))
            : null;

    /// <summary>
    /// Gets the instance fields of a class or a structure, in the order of declaration: the backing fields of the properties of the positional parameters of a record, the fields and the backing fields of the auto-properties, in the order of the parts, then the fields of the captured parameters of a primary constructor.
    /// </summary>
    /// <param name="type">The class or the structure.</param>
    /// <returns>The fields.</returns>
    public static List<InstanceField> GetInstanceFields(INamedTypeSymbol type)
    {
        List<InstanceField> FieldList = [];
        List<TypeDeclarationSyntax> Parts = GetDeclarations<TypeDeclarationSyntax>(type);

        AddPositionalFields(type, Parts, FieldList);

        foreach (MemberDeclarationSyntax Member in Parts.SelectMany(p => p.Members))
        {
            if (Member is FieldDeclarationSyntax Declaration)
                AddDeclaredFields(type, Declaration, FieldList);
            else if (Member is PropertyDeclarationSyntax PropertySyntax && IsAutoProperty(PropertySyntax))
                AddAutoProperty(type, PropertySyntax, FieldList);
        }

        foreach ((IParameterSymbol Parameter, ParameterSyntax Syntax) in GetCapturedParameters(type))
            FieldList.Add(new(Parameter, Parameter.Type, Syntax.Identifier, Initializer: null, IsReadOnly: true, IsRequired: false));

        return FieldList;
    }

    /// <summary>
    /// Gets the parameters of the primary constructor of a class or a structure that are captured: used outside the initializers of fields and properties and the arguments of the base class.
    /// </summary>
    /// <param name="type">The class or the structure.</param>
    /// <returns>The captured parameters, with their declarations.</returns>
    /// <exception cref="UnsupportedException">A parameter is assigned.</exception>
    public static List<(IParameterSymbol Parameter, ParameterSyntax Syntax)> GetCapturedParameters(INamedTypeSymbol type)
    {
        List<(IParameterSymbol Parameter, ParameterSyntax Syntax)> CapturedList = [];

        if (GetPrimaryConstructor(type) is not (IMethodSymbol Constructor, TypeDeclarationSyntax Declaration) || Declaration.ParameterList is not ParameterListSyntax ParameterList)
            return CapturedList;

        foreach (IParameterSymbol Parameter in Constructor.Parameters)
        {
            List<IdentifierNameSyntax> UseList = [.. GetDeclarations<TypeDeclarationSyntax>(type).SelectMany(p => p.DescendantNodes()).OfType<IdentifierNameSyntax>().Where(p => IsUseOf(p, Parameter))];

            CheckNotAssigned(type, Parameter, UseList);

            if (UseList.Any(p => !IsInitializerUse(p)))
                CapturedList.Add((Parameter, ParameterList.Parameters[Parameter.Ordinal]));
        }

        return CapturedList;
    }

    /// <summary>
    /// Gets whether a reference to a parameter is the use of a captured parameter of a primary constructor, which reads the field that keeps its value.
    /// </summary>
    /// <param name="reference">The reference.</param>
    /// <returns><see langword="true"/> if the parameter belongs to a primary constructor and the reference is outside the initializers of fields and properties and
    /// the arguments of the base class, where the parameter itself is used; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool IsCapturedParameterUse(IParameterReferenceOperation reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        return reference.Parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } Constructor &&
               Constructor.DeclaringSyntaxReferences.Any(p => p.GetSyntax() is TypeDeclarationSyntax) &&
               !IsInitializerUse(reference.Syntax);
    }

    /// <summary>
    /// Gets the static fields of a class, other than <see langword="const"/> fields, including the backing fields of its static auto-properties, in the order of the parts and of declaration.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The fields.</returns>
    public static List<InstanceField> GetStaticFields(INamedTypeSymbol type)
    {
        List<InstanceField> FieldList = [];

        foreach (TypeDeclarationSyntax Part in GetDeclarations<TypeDeclarationSyntax>(type))
        {
            foreach (MemberDeclarationSyntax Member in Part.Members)
            {
                if (Member is FieldDeclarationSyntax Declaration)
                {
                    foreach (VariableDeclaratorSyntax Declarator in Declaration.Declaration.Variables)
                        if (type.GetMembers(Declarator.Identifier.ValueText).OfType<IFieldSymbol>().FirstOrDefault() is IFieldSymbol { IsStatic: true, IsConst: false } Field)
                            FieldList.Add(new(Field, Field.Type, Declarator.Identifier, Declarator.Initializer, Field.IsReadOnly, Field.IsRequired));
                }
                else if (Member is PropertyDeclarationSyntax PropertySyntax && IsAutoProperty(PropertySyntax) &&
                         type.GetMembers(PropertySyntax.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault() is IPropertySymbol { IsStatic: true } Property)
                {
                    FieldList.Add(new(Property, Property.Type, PropertySyntax.Identifier, PropertySyntax.Initializer, Property.SetMethod is null || Property.SetMethod.IsInitOnly, Property.IsRequired));
                }
            }
        }

        return FieldList;
    }

    /// <summary>
    /// Gets whether a constructor is the copy constructor that C# generates for a record, which is not translated.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <returns><see langword="true"/> if the constructor is the generated copy constructor; otherwise, <see langword="false"/>.</returns>
    public static bool IsGeneratedCopyConstructor(IMethodSymbol constructor)
        => constructor.ContainingType.IsRecord && constructor.IsImplicitlyDeclared && constructor.Parameters.Length == 1 &&
           constructor.Parameters[0].Type.Equals(constructor.ContainingType, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a constructor is the parameterless constructor that C# provides for a class or a record class with no constructor.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <returns><see langword="true"/> if the constructor is implicit; otherwise, <see langword="false"/>.</returns>
    public static bool IsImplicitClassConstructor(IMethodSymbol constructor)
        => constructor is { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: true, ContainingType.TypeKind: TypeKind.Class, Parameters.IsEmpty: true };

    /// <summary>
    /// Gets the type of a field or a property.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <exception cref="InvalidOperationException">The member is neither a field nor a property.</exception>
    public static ITypeSymbol GetMemberType(ISymbol member)
        => member is IPropertySymbol Property ? Property.Type :
           member is IFieldSymbol Field ? Field.Type :
           throw new InvalidOperationException($"The member {member.Name} is neither a field nor a property.");

    /// <summary>
    /// Gets whether a member is declared in an extension block.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is declared in an extension block; otherwise, <see langword="false"/>.</returns>
    public static bool IsExtensionMember(ISymbol member)
        => member.ContainingType is { IsExtension: true };

    /// <summary>
    /// Gets the static method that implements a member of an extension block.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <exception cref="InvalidOperationException">The member has no implementation method.</exception>
    public static IMethodSymbol GetExtensionImplementation(IMethodSymbol member)
        => member.OriginalDefinition.AssociatedExtensionImplementation ?? throw new InvalidOperationException($"The extension member {member.Name} has no implementation method.");

    /// <summary>
    /// Gets the static method that implements a member of an extension block, or the member itself for any other member.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <remarks>
    /// An extension member is represented by its implementation method, a static method of the static class, which holds its parameters and variables.
    /// </remarks>
    public static ISymbol ToExtensionImplementation(ISymbol member)
        => member is IMethodSymbol { ContainingType.IsExtension: true, AssociatedExtensionImplementation: IMethodSymbol Implementation } ? Implementation : member;

    /// <summary>
    /// Gets the member of an extension block that a static method implements, or the method itself for any other method.
    /// </summary>
    /// <param name="method">The method, which is not constructed.</param>
    /// <remarks>
    /// The call of an extension member as a static method names its implementation method, which has the same source, but whose contract is that of the member.
    /// </remarks>
    public static IMethodSymbol ToExtensionMember(IMethodSymbol method)
        => method.IsStatic && method.ContainingType is INamedTypeSymbol { IsExtension: false } Type
            ? Type.GetTypeMembers().Where(p => p.IsExtension).SelectMany(p => p.GetMembers()).OfType<IMethodSymbol>().FirstOrDefault(p => method.Equals(p.AssociatedExtensionImplementation?.OriginalDefinition, SymbolEqualityComparer.Default)) ?? method
            : method;

    /// <summary>
    /// Gets the member that contains a local function or a lambda, at any depth.
    /// </summary>
    /// <param name="localFunction">The local function or the lambda.</param>
    public static ISymbol GetContainingMember(IMethodSymbol localFunction)
    {
        ISymbol Member = localFunction.ContainingSymbol;

        while (Member is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction })
            Member = Member.ContainingSymbol;

        return Member;
    }

    /// <summary>
    /// Gets the identifier of a member, of a local function or of a lambda, which contains parameters and variables: the documentation comment ID of a member, and,
    /// for a local function or a lambda, the identifier of the member that contains it, followed by its number and its name.
    /// </summary>
    /// <param name="container">The member, the local function or the lambda.</param>
    /// <returns>The identifier.</returns>
    public static string GetContainerId(ISymbol container)
    {
        if (container is not IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction } Nested)
            return Identifiers.GetMemberId(ToExtensionImplementation(container));

        ISymbol Member = ToExtensionImplementation(GetContainingMember(Nested));
        int Number = GetNestedNumber(Member, Nested);

        // The parameters of a lambda are represented by the number of the lambda followed by their name.
        return Nested.MethodKind == MethodKind.LocalFunction
            ? Identifiers.GetNestedId(Identifiers.GetMemberId(Member), Number, Nested.Name)
            : Identifiers.GetLocalId(Identifiers.GetMemberId(Member), Number.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Gets the type parameters that a local function can use: those of the method and of the local functions that contain it, then its own.
    /// </summary>
    /// <param name="localFunction">The local function.</param>
    public static List<ITypeParameterSymbol> GetLocalFunctionTypeParameters(IMethodSymbol localFunction)
    {
        List<ITypeParameterSymbol> TypeParameterList = [];

        for (ISymbol? Current = localFunction; Current is IMethodSymbol Method; Current = Method.ContainingSymbol)
        {
            TypeParameterList.InsertRange(0, Method.TypeParameters);

            if (Method.MethodKind is not (MethodKind.LocalFunction or MethodKind.AnonymousFunction))
                break;
        }

        return TypeParameterList;
    }

    /// <summary>
    /// Gets the <see langword="ref"/> and <see langword="out"/> parameters of a method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <remarks>
    /// The out and ref parameters of a method, which are translated to additional return values. An in or ref readonly parameter is a plain parameter.
    /// </remarks>
    public static List<IParameterSymbol> GetReferenceParameters(IMethodSymbol method)
        => [.. method.Parameters.Where(IsReferenceParameter)];

    /// <summary>
    /// Gets whether a parameter is a <see langword="ref"/> or <see langword="out"/> parameter.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> if the parameter is a <see langword="ref"/> or <see langword="out"/> parameter; otherwise, <see langword="false"/>.</returns>
    public static bool IsReferenceParameter(IParameterSymbol parameter)
        => parameter.RefKind is RefKind.Ref or RefKind.Out;

    /// <summary>
    /// Gets the <c>Equals</c> method that a type declares for its own type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The method, or <see langword="null"/> if the type doesn't declare it.</returns>
    public static IMethodSymbol? GetDeclaredEquals(INamedTypeSymbol type)
        => type.GetMembers(nameof(Equals)).OfType<IMethodSymbol>().FirstOrDefault(p => !p.IsImplicitlyDeclared && p.Parameters.Length == 1 && p.Parameters[0].Type.Equals(type, SymbolEqualityComparer.Default));

    /// <summary>
    /// Gets whether a method is one of the members that define the equality of a record.
    /// </summary>
    /// <param name="type">The type that contains the method.</param>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the type is a record and the method is its declared <c>Equals</c> method or <c>GetHashCode</c>; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The Equals(&lt;&lt;record&gt;&gt;) and GetHashCode() methods declared by a record are not translated as methods: the first replaces the comparison of the fields, and the
    /// second is accepted and not translated.
    /// </remarks>
    public static bool IsRecordEqualityMember(INamedTypeSymbol type, IMethodSymbol method)
        => type.IsRecord && (method.Equals(GetDeclaredEquals(type), SymbolEqualityComparer.Default) || (method.Name == nameof(GetHashCode) && method.Parameters.IsEmpty));

    private static (IMethodSymbol Constructor, TypeDeclarationSyntax Declaration)? GetPrimaryConstructor(INamedTypeSymbol type)
    {
        foreach (IMethodSymbol Constructor in type.InstanceConstructors)
            if (Constructor.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<TypeDeclarationSyntax>().FirstOrDefault() is TypeDeclarationSyntax Declaration)
                return (Constructor, Declaration);

        return null;
    }

    // A use of a parameter is written if it is the target of an assignment, including a deconstruction, an increment, a decrement or a ref or out argument.
    // A use in the initializer of a field or a property, or in the arguments of the base class, which are evaluated by the primary constructor.
    private static bool IsInitializerUse(SyntaxNode use)
        => use.Ancestors().Any(p => p is PrimaryConstructorBaseTypeSyntax) ||
           use.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
           {
               FieldDeclarationSyntax => true,
               PropertyDeclarationSyntax { Initializer: EqualsValueClauseSyntax Initializer } => Initializer.Span.Contains(use.Span),
               _ => false,
           };

    private static bool IsWrittenUse(IdentifierNameSyntax use, IParameterSymbol parameter)
        => parameter.ContainingAssembly is ISourceAssemblySymbol Source &&
           Source.Compilation.GetSemanticModel(use.SyntaxTree).GetOperation(use) is IOperation Reference &&
           OperationRules.IsWrittenReference(Reference);

    private static bool IsUseOf(IdentifierNameSyntax name, IParameterSymbol parameter)
        => name.Identifier.ValueText == parameter.Name &&
           parameter.ContainingAssembly is ISourceAssemblySymbol Source &&
           SymbolEqualityComparer.Default.Equals(Source.Compilation.GetSemanticModel(name.SyntaxTree).GetSymbolInfo(name).Symbol, parameter);

    // The lambdas and local functions of a member are numbered together from 1, in the order of the source, including nested ones.
    private static int GetNestedNumber(ISymbol member, IMethodSymbol localFunction)
    {
        SyntaxNode Declaration = localFunction.DeclaringSyntaxReferences[0].GetSyntax();
        List<SyntaxNode> NestedList = [.. member.DeclaringSyntaxReferences.SelectMany(p => p.GetSyntax().DescendantNodes()).Where(p => p is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)];

        return NestedList.IndexOf(Declaration) + 1;
    }

    private static void AddPositionalFields(INamedTypeSymbol type, List<TypeDeclarationSyntax> parts, List<InstanceField> fieldList)
    {
        foreach (TypeDeclarationSyntax Part in parts)
            foreach (ParameterSyntax Parameter in Part.ParameterList?.Parameters ?? default)
                if (GetPositionalProperty(type, Parameter) is IPropertySymbol Property)
                    fieldList.Add(new(Property, Property.Type, Parameter.Identifier, Initializer: null, IsReadOnly: true, Property.IsRequired));
    }

    private static void AddDeclaredFields(INamedTypeSymbol type, FieldDeclarationSyntax declaration, List<InstanceField> fieldList)
    {
        foreach (VariableDeclaratorSyntax Declarator in declaration.Declaration.Variables)
            if (type.GetMembers(Declarator.Identifier.ValueText).OfType<IFieldSymbol>().FirstOrDefault() is IFieldSymbol { IsStatic: false, IsConst: false } Field)
                fieldList.Add(new(Field, Field.Type, Declarator.Identifier, Declarator.Initializer, Field.IsReadOnly || type.IsReadOnly, Field.IsRequired));
    }

    private static void AddAutoProperty(INamedTypeSymbol type, PropertyDeclarationSyntax syntax, List<InstanceField> fieldList)
    {
        if (type.GetMembers(syntax.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault() is IPropertySymbol { IsStatic: false } Property)
            fieldList.Add(new(Property, Property.Type, syntax.Identifier, syntax.Initializer, Property.SetMethod is null || Property.SetMethod.IsInitOnly, Property.IsRequired));
    }

    private static void CheckNotAssigned(INamedTypeSymbol type, IParameterSymbol parameter, List<IdentifierNameSyntax> useList)
    {
        foreach (IdentifierNameSyntax Use in useList)
            if (IsWrittenUse(Use, parameter))
                throw UnsupportedException.Create(UnsupportedCode.AssignedPrimaryConstructorParameter, $"The parameter {parameter.Name} of the primary constructor of {type.ToDisplayString()} is assigned.", Use.GetLocation());
    }
}
