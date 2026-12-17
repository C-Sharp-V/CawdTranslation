namespace CSharpV.Cawd.Translation;

using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Declares the getters of the properties of external types as functions, and decides which ones read no mutable state (see the External Types section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string CompilerGeneratedAttributeName = "CompilerGeneratedAttribute";
    private const string CompilerServicesNamespace = "System.Runtime.CompilerServices";

    /// <summary>
    /// Gets whether a method is an external getter: the <see langword="get"/> accessor of a property of an external type, other than an indexer, that is
    /// declared, neither virtual, abstract, an override nor declared in an interface, and that cannot throw. It is assumed to have no effect.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an external getter; otherwise, <see langword="false"/>.</returns>
    private bool IsExternalGetter(IMethodSymbol method)
        => IsExternalGetterAccessor(method) && Members.IsDeclaredExternalMethod(method.OriginalDefinition);

    // An external getter, without the check that its declaration can be generated, which generates it: the generation itself uses this test. A getter that
    // implements an interface getter, or overrides another one, would have to be a method as the getter it follows, and a getter whose type needs nullable forms
    // has type parameters, which only methods have.
    private bool IsExternalGetterAccessor(IMethodSymbol method)
        => method is { MethodKind: MethodKind.PropertyGet, IsVirtual: false, IsAbstract: false, IsOverride: false, AssociatedSymbol: IPropertySymbol { IsIndexer: false } } &&
           method.ContainingType is { TypeKind: not TypeKind.Interface } Type &&
           Externals.IsExternalType(Type.OriginalDefinition) &&
           !Identifiers.GetFollowedMethods(method.OriginalDefinition, Framework).Any() &&
           GetNullableForms(method.OriginalDefinition, Location.None).Count == 0 &&
           !Catalog.FrameworkMethodCanThrow(method.OriginalDefinition);

    /// <summary>
    /// Gets whether a method is an external getter that reads no mutable state: the getter of an auto-property, marked by the compiler, with an
    /// <see langword="init"/> accessor, whose value is fixed when the object is created. A get-only auto-property is not one, since the private accessors of a
    /// referenced type are not visible, and a private <see langword="set"/> accessor would look the same.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is an external getter that reads no mutable state; otherwise, <see langword="false"/>.</returns>
    private bool IsStateFreeExternalGetter(IMethodSymbol method)
        => IsExternalGetter(method) && IsStateFreeAccessor(method);

    // The getter of an auto-property with an init accessor.
    private static bool IsStateFreeAccessor(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol { SetMethod.IsInitOnly: true } &&
           method.GetAttributes().Any(p => p.AttributeClass is { Name: CompilerGeneratedAttributeName } Attribute && Attribute.ContainingNamespace.ToDisplayString() == CompilerServicesNamespace);

    // function <<#name>>(): <<type>> in a trait, function {:axiom} for a redeclaration in a class and in a datatype, and static function {:axiom} for a static
    // property, followed by reads * unless the getter reads no mutable state.
    private void WriteExternalGetterFunction(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature, bool isRedeclaration)
    {
        string Name = Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(method)), method.Name, Location.None);
        bool IsAxiom = isRedeclaration || method.IsStatic || method.ContainingType.TypeKind == TypeKind.Struct;

        writer.WriteText(method.IsStatic ? "static function " : "function ", Counterpart.Approximate);
        writer.WriteText(IsAxiom ? $"{{:axiom}} {Name}(): " : $"{Name}(): ", Counterpart.Approximate);
        WriteType(writer, signature.ReturnType, Counterpart.Approximate, Location.None);
        writer.WriteLine();

        if (IsStateFreeAccessor(method))
            return;

        writer.Indent();
        writer.WriteText("reads *", Counterpart.Approximate);
        writer.WriteLine();
        writer.Unindent();
    }
}
