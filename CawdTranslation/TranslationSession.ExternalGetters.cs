namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;

/// <content>
/// Declares the getters of the properties of external types as functions, and decides which ones read no mutable state (see the External Types section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    // function <<#name>>(): <<type>> in a trait, function {:axiom} for a redeclaration in a class and in a datatype, and static function {:axiom} for a static
    // property, followed by reads * unless the getter reads no mutable state.
    private void WriteExternalGetterFunction(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature, bool isRedeclaration)
    {
        string Name = Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(method)), method.Name, Location.None);
        bool IsAxiom = isRedeclaration || method.IsStatic || method.ContainingType.TypeKind == TypeKind.Struct;

        writer.WriteText(method.IsStatic ? "static function " : "function ", Counterpart.Approximate);
        writer.WriteText(IsAxiom ? $"{{:axiom}} {Name}(): " : $"{Name}(): ", Counterpart.Approximate);
        Types.WriteType(writer, signature.ReturnType, Counterpart.Approximate, Location.None);
        writer.WriteLine();

        if (MethodAnalysis.IsStateFreeAccessor(method))
            return;

        writer.Indent();
        writer.WriteText("reads *", Counterpart.Approximate);
        writer.WriteLine();
        writer.Unindent();
    }
}
