namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the state of a class that no other assembly can write, which invariants can read (see the Invariants Over Mutable State section of the specification).
/// </summary>
internal static class GuardedState
{
    private const string FriendAttributeName = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";
    private static readonly string[] TestSuffixes = [".Test", ".Tests", ".UnitTests", ".IntegrationTests"];

    /// <summary>
    /// Gets whether a member is in the guarded state of its class: an instance field that is not <see langword="readonly"/>, or an instance auto-property with a <c>set</c> accessor that cannot be overridden, that no other assembly can write.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is in the guarded state; otherwise, <see langword="false"/>.</returns>
    public static bool IsGuarded(ISymbol member)
        => member is { IsStatic: false, ContainingType: { TypeKind: TypeKind.Class } Type } &&
           GetWriter(member) is ISymbol Writer &&
           !IsWritableFromOtherAssemblies(Type, Writer);

    /// <summary>
    /// Gets whether a member implements a member of an interface, in the class that declares it or in a derived class of the assembly. Only a public member can, unless the implementation is explicit.
    /// </summary>
    /// <param name="type">The class that declares the member.</param>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member implements a member of an interface; otherwise, <see langword="false"/>.</returns>
    public static bool ImplementsInterface(INamedTypeSymbol type, ISymbol member)
        => member.DeclaredAccessibility == Accessibility.Public &&
           GetTypeAndDerivedTypes(type).Any(p => p.AllInterfaces.SelectMany(q => q.GetMembers()).Any(q => SymbolEqualityComparer.Default.Equals(p.FindImplementationForInterfaceMember(q)?.OriginalDefinition, member.OriginalDefinition)));

    // The symbol whose accessibility decides who can write a member: the field, or the set accessor of the auto-property.
    private static ISymbol? GetWriter(ISymbol member)
        => member switch
        {
            IFieldSymbol { IsReadOnly: false, IsConst: false, IsImplicitlyDeclared: false } => member,
            IPropertySymbol { SetMethod: { IsInitOnly: false } Setter, IsVirtual: false, IsAbstract: false, IsOverride: false } when IsAutoProperty(member) => Setter,
            _ => null,
        };

    /// <summary>
    /// Gets whether a property is an auto-property.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> if the property is an auto-property; otherwise, <see langword="false"/>.</returns>
    public static bool IsAutoProperty(ISymbol property)
        => property.DeclaringSyntaxReferences.Any(p => p.GetSyntax() is PropertyDeclarationSyntax Syntax && DeclarationRules.IsAutoProperty(Syntax));

    /// <summary>
    /// Gets whether another assembly, other than a test assembly, can write a field or a property.
    /// </summary>
    /// <param name="type">The type that declares the field or the property.</param>
    /// <param name="writer">The field, or the <c>set</c> accessor of the property.</param>
    /// <returns><see langword="true"/> if another assembly can write the field or the property; otherwise, <see langword="false"/>.</returns>
    public static bool IsWritableFromOtherAssemblies(INamedTypeSymbol type, ISymbol writer)
    {
        bool HasFriend = HasProductFriend(type.ContainingAssembly);

        return ImplementsInterface(type, writer) ||
               (IsAccessibleFromOtherAssemblies(writer, HasFriend) && (HasFriend || !IsWritableByDerivedTypesOnly(writer) || GetTypeAndDerivedTypes(type).Any(IsDerivableFromOtherAssemblies)));
    }

    // The code of a test assembly is not part of the product, and is trusted to keep the invariants.
    private static bool HasProductFriend(IAssemblySymbol assembly)
        => assembly.GetAttributes().Any(p => p is { AttributeClass: INamedTypeSymbol Attribute, ConstructorArguments: [{ Value: string FriendName }] } &&
                                             Attribute.ToDisplayString() == FriendAttributeName &&
                                             !IsTestAssembly(FriendName));

    // The name of the assembly can be followed by its public key.
    private static bool IsTestAssembly(string friendName)
    {
        string Name = friendName.Split(',')[0].Trim();

        return TestSuffixes.Any(p => Name.EndsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsAccessibleFromOtherAssemblies(ISymbol symbol, bool hasFriend)
    {
        for (ISymbol? Current = symbol; Current is not null; Current = Current.ContainingType)
            if (Current.DeclaredAccessibility == Accessibility.Private || (!hasFriend && Current.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal))
                return false;

        return true;
    }

    // For an assembly without friend, where what is internal is not accessible from other assemblies.
    private static bool IsWritableByDerivedTypesOnly(ISymbol writer)
        => writer.DeclaredAccessibility is Accessibility.Protected or Accessibility.ProtectedOrInternal;

    private static bool IsDerivableFromOtherAssemblies(INamedTypeSymbol type)
        => !type.IsSealed && type.InstanceConstructors.Any(p => IsAccessibleFromOtherAssemblies(p, hasFriend: false));

    /// <summary>
    /// Gets a class and the classes of its assembly that derive from it.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The classes.</returns>
    public static IEnumerable<INamedTypeSymbol> GetTypeAndDerivedTypes(INamedTypeSymbol type)
        => GetTypesOf(type.ContainingAssembly).Where(p => IsSameOrDerived(p, type));

    /// <summary>
    /// Gets the types of an assembly, including the nested types.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    public static IEnumerable<INamedTypeSymbol> GetTypesOf(IAssemblySymbol assembly)
        => GetTypes(assembly.GlobalNamespace);

    private static bool IsSameOrDerived(INamedTypeSymbol candidate, INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = candidate; Current is not null; Current = Current.BaseType)
            if (SymbolEqualityComparer.Default.Equals(Current.OriginalDefinition, type.OriginalDefinition))
                return true;

        return false;
    }

    private static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceOrTypeSymbol container)
    {
        Stack<INamespaceOrTypeSymbol> PendingStack = new([container]);

        while (PendingStack.Count > 0)
        {
            INamespaceOrTypeSymbol Current = PendingStack.Pop();

            if (Current is INamedTypeSymbol Type)
                yield return Type;

            foreach (INamespaceOrTypeSymbol Member in Current.GetMembers().OfType<INamespaceOrTypeSymbol>())
                PendingStack.Push(Member);
        }
    }
}
