namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Builds the fully prefixed forms of the identifiers of a translation, from which their Dafny names are hashed (see the Identifiers section of the specification).
/// </summary>
internal static class Identifiers
{
    private const char Separator = '/';

    /// <summary>
    /// Gets the fully prefixed form of a type: the documentation comment ID of its original definition.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The identifier, such as <c>T:My.Namespace.Foo</c>.</returns>
    public static string GetTypeId(ITypeSymbol type)
        => GetDocumentationCommentId(type.OriginalDefinition);

    /// <summary>
    /// Gets the fully prefixed form of a member that is named after its full documentation comment ID: a field, a constructor, an implementation method, or a property for the backing field of an auto-property.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>The identifier, such as <c>F:My.Namespace.Foo.count</c>.</returns>
    public static string GetMemberId(ISymbol member)
        => GetDocumentationCommentId(member.OriginalDefinition);

    /// <summary>
    /// Gets the reference to a type in the format of the parameters of documentation comment IDs, used by the framework manifest for base classes and
    /// interfaces: a named type with its type arguments in braces, a type parameter of a type as a backquote followed by its position among the type parameters
    /// of the type and of its containing types, a type parameter of a method with two backquotes, and an array with brackets.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The reference, such as <c>System.Collections.Generic.IReadOnlyList{`0}</c>.</returns>
    public static string GetTypeReference(ITypeSymbol type)
        => type switch
        {
            IArrayTypeSymbol Array => $"{GetTypeReference(Array.ElementType)}[]",
            ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } Parameter => $"``{Parameter.Ordinal.ToString(CultureInfo.InvariantCulture)}",
            ITypeParameterSymbol Parameter => $"`{GetTypeParameterPosition(Parameter).ToString(CultureInfo.InvariantCulture)}",
            INamedTypeSymbol Named => GetNamedTypeReference(Named),
            _ => type.ToDisplayString(),
        };

    private static string GetNamedTypeReference(INamedTypeSymbol type)
    {
        string Container = type.ContainingType is INamedTypeSymbol Containing ? GetNamedTypeReference(Containing) :
                           type.ContainingNamespace is { IsGlobalNamespace: false } Namespace ? Namespace.ToDisplayString() :
                           string.Empty;
        string Prefix = Container.Length > 0 ? $"{Container}." : string.Empty;

        return type.TypeArguments.IsEmpty
            ? $"{Prefix}{type.Name}"
            : $"{Prefix}{type.Name}{{{string.Join(",", type.TypeArguments.Select(GetTypeReference))}}}";
    }

    // The position of a type parameter of a type among the type parameters of the type and of its containing types, from the outermost.
    private static int GetTypeParameterPosition(ITypeParameterSymbol parameter)
    {
        int Position = parameter.Ordinal;

        for (INamedTypeSymbol? Containing = parameter.DeclaringType?.ContainingType; Containing is not null; Containing = Containing.ContainingType)
            Position += Containing.TypeParameters.Length;

        return Position;
    }

    /// <summary>
    /// Gets the fully prefixed form of a parameter or a local variable of a member, or of a local function.
    /// </summary>
    /// <param name="containerId">The identifier of the member or of the local function that contains it.</param>
    /// <param name="name">The name of the parameter or the variable.</param>
    /// <returns>The identifier, such as <c>M:My.Namespace.Foo.test(System.Int32)/x</c>.</returns>
    public static string GetLocalId(string containerId, string name)
        => $"{containerId}{Separator}{name}";

    /// <summary>
    /// Gets the fully prefixed form of a lambda or a local function, or of a parameter of a lambda: the identifier of the member that contains it, followed by its number among the lambdas and local functions of the member, and by a name.
    /// </summary>
    /// <param name="memberId">The identifier of the member that contains the lambda or the local function.</param>
    /// <param name="number">The number of the lambda or the local function, from 1, in the order of the source.</param>
    /// <param name="name">The name of the local function, or of the parameter of the lambda.</param>
    /// <returns>The identifier, such as <c>M:My.Namespace.Foo.test(System.Int32)/2/x</c>.</returns>
    public static string GetNestedId(string memberId, int number, string name)
        => $"{memberId}{Separator}{number.ToString(CultureInfo.InvariantCulture)}{Separator}{name}";

    /// <summary>
    /// Gets the signature of a method: the part of its documentation comment ID that follows the name of its containing type and a dot.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The signature, such as <c>test(System.Int32)</c>.</returns>
    public static string GetSignature(IMethodSymbol method)
    {
        string MethodId = GetDocumentationCommentId(method.OriginalDefinition);
        string TypeId = GetTypeId(method.ContainingType);

        // The documentation comment ID of the method begins with "M:" and that of the type with "T:", which leaves the name of the type, then a dot.
        return MethodId[(TypeId.Length + 1)..];
    }

    /// <summary>
    /// Gets the fully prefixed form of a root method: its signature, or its documentation comment ID if it is a method of an external type that hides an inherited method, such as <c>IEnumerable&lt;T&gt;.GetEnumerator</c>, which would otherwise have the name of the method it hides.
    /// </summary>
    /// <param name="root">The root method.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <returns>The identifier, such as <c>test(System.Int32)</c>.</returns>
    public static string GetRootSignature(IMethodSymbol root, FrameworkDescription framework)
        => IsHidingExternalMethod(root, framework) ? GetMemberId(root) : GetSignature(root);

    // The types declared in the framework are left out: their names are those of the declarations already built. In source code, method hiding is not supported.
    private static bool IsHidingExternalMethod(IMethodSymbol root, FrameworkDescription framework)
    {
        INamedTypeSymbol Type = root.ContainingType;

        if (root.IsStatic || root.MethodKind == MethodKind.Constructor || !root.DeclaringSyntaxReferences.IsEmpty || framework.TryGetType(Type, out _))
            return false;

        string Signature = GetSignature(root);

        return GetInheritedTypes(Type).SelectMany(p => p.GetMembers(root.Name)).OfType<IMethodSymbol>().Any(p =>
            p is { IsStatic: false, DeclaredAccessibility: Accessibility.Public } && GetSignature(p) == Signature && framework.IsFollowed(Type, p.ContainingType));
    }

    private static IEnumerable<INamedTypeSymbol> GetInheritedTypes(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Base = type.BaseType; Base is not null; Base = Base.BaseType)
            yield return Base;

        foreach (INamedTypeSymbol Interface in type.AllInterfaces)
            yield return Interface;
    }

    /// <summary>
    /// Gets the fully prefixed form of a method or an accessor: the signature of its root method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <param name="methodId">The identifier, if the method has a single root method.</param>
    /// <param name="unsupported">The unsupported feature, if the method has several root methods.</param>
    /// <returns><see langword="true"/> if the method has a single root method; otherwise, <see langword="false"/>.</returns>
    public static bool TryGetMethodId(IMethodSymbol method, FrameworkDescription framework, out string methodId, out Unsupported unsupported)
    {
        methodId = string.Empty;

        if (!TryGetRootMethod(method, framework, out IMethodSymbol Root, out unsupported))
            return false;

        methodId = GetRootSignature(Root, framework);
        return true;
    }

    /// <summary>
    /// Gets the fully prefixed form of a type parameter: the identifier of its type followed by its name, or the signature of the root method of its method followed by the name of the corresponding type parameter of the root method.
    /// </summary>
    /// <param name="typeParameter">The type parameter.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <param name="typeParameterId">The identifier, if the method of the type parameter has a single root method.</param>
    /// <param name="unsupported">The unsupported feature, if the method of the type parameter has several root methods.</param>
    /// <returns><see langword="true"/> if the identifier was obtained; otherwise, <see langword="false"/>.</returns>
    public static bool TryGetTypeParameterId(ITypeParameterSymbol typeParameter, FrameworkDescription framework, out string typeParameterId, out Unsupported unsupported)
    {
        typeParameterId = string.Empty;
        unsupported = Unsupported.Empty;

        if (typeParameter.DeclaringMethod is not IMethodSymbol Method)
        {
            typeParameterId = GetLocalId(GetTypeId(typeParameter.ContainingType), typeParameter.Name);
            return true;
        }

        // A local function cannot be overridden: its type parameters are represented by its own identifier, followed by their name.
        if (Method.MethodKind == MethodKind.LocalFunction)
        {
            typeParameterId = GetLocalId(DeclarationRules.GetContainerId(Method.OriginalDefinition), typeParameter.Name);
            return true;
        }

        if (!TryGetRootMethod(Method, framework, out IMethodSymbol Root, out unsupported))
            return false;

        typeParameterId = GetLocalId(GetRootSignature(Root, framework), Root.TypeParameters[typeParameter.Ordinal].Name);
        return true;
    }

    /// <summary>
    /// Gets the root method of a method: the method found by following, from the method, the method that it overrides or the interface method that it implements, until a method that does neither is reached.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <param name="root">The original definition of the root method, if there is a single one.</param>
    /// <param name="unsupported">The unsupported feature, if there are several root methods.</param>
    /// <returns><see langword="true"/> if the method has a single root method; otherwise, <see langword="false"/>.</returns>
    public static bool TryGetRootMethod(IMethodSymbol method, FrameworkDescription framework, out IMethodSymbol root, out Unsupported unsupported)
    {
        List<IMethodSymbol> RootList = [];
        CollectRootMethods(method.OriginalDefinition, framework, RootList);

        root = RootList[0];
        unsupported = Unsupported.Empty;

        if (RootList.Count == 1)
            return true;

        string RootNames = string.Join(", ", RootList.Select(p => p.ToDisplayString()));
        unsupported = Unsupported.Create(UnsupportedCode.SeveralRootMethods, $"The method {method.ToDisplayString()} overrides or implements several methods: {RootNames}.", GetLocation(method));
        return false;
    }

    private static void CollectRootMethods(IMethodSymbol method, FrameworkDescription framework, List<IMethodSymbol> rootList)
    {
        List<IMethodSymbol> FollowedList = [.. GetFollowedMethods(method, framework)];

        if (FollowedList.Count == 0)
        {
            if (!rootList.Contains(method, SymbolEqualityComparer.Default))
                rootList.Add(method);

            return;
        }

        foreach (IMethodSymbol Followed in FollowedList)
            CollectRootMethods(Followed.OriginalDefinition, framework, rootList);
    }

    /// <summary>
    /// Gets the methods that a method is followed to: the method it overrides and the interface methods it implements, when the framework allows it, constructed
    /// with the type arguments of their types in the type of the method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <returns>The followed methods.</returns>
    public static IEnumerable<IMethodSymbol> GetFollowedMethods(IMethodSymbol method, FrameworkDescription framework)
    {
        INamedTypeSymbol Type = method.ContainingType;

        if (method.OverriddenMethod is IMethodSymbol Overridden && framework.IsFollowed(Type, Overridden.ContainingType))
            yield return Overridden;

        foreach (INamedTypeSymbol Interface in Type.AllInterfaces.Where(p => framework.IsFollowed(Type, p)))
            foreach (IMethodSymbol InterfaceMethod in Interface.GetMembers().OfType<IMethodSymbol>())
                if (SymbolEqualityComparer.Default.Equals(Type.FindImplementationForInterfaceMember(InterfaceMethod)?.OriginalDefinition, method.OriginalDefinition))
                    yield return InterfaceMethod;
    }

    /// <summary>
    /// Gets the declaration whose types the translated declaration of a method takes: the first declaration of the method that the method overrides or implements, directly or through other methods, constructed with the type arguments of its type. A method that follows no method, or methods with several first declarations, keeps its own types.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="framework">The description of the framework, which restricts what is followed from its types.</param>
    /// <returns>The declaration.</returns>
    /// <remarks>
    /// Dafny requires the same types in all the declarations of a method, for example string? for StringComparer.GetHashCode(string), which implements
    /// IEqualityComparer&lt;string?&gt;.GetHashCode, and for each override of ToString, whose result can be null in object.ToString.
    /// </remarks>
    public static IMethodSymbol GetFirstDeclaration(IMethodSymbol method, FrameworkDescription framework)
        => GetFollowedMethods(method, framework).Select(p => GetFirstDeclaration(p, framework)).Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).ToList() is [IMethodSymbol Implemented] ? Implemented : method;

    private static Location GetLocation(ISymbol symbol)
        => symbol.Locations.FirstOrDefault() ?? Location.None;

    // Every symbol that the translation names has a documentation comment ID: types, methods, fields and properties.
    private static string GetDocumentationCommentId(ISymbol symbol)
        => symbol.GetDocumentationCommentId() ?? string.Empty;
}
