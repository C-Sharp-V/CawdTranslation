namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the delegate types declared in a compilation of the list to traits, whose values are closures (see the Delegate Types section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    // trait <<#name>><<typeParameters>> extends object { <<invoke>> }, where invoke is the Invoke method, with the frame clause of all methods.
    private void TranslateDelegate(INamedTypeSymbol type)
    {
        DelegateDeclarationSyntax Declaration = DeclarationRules.GetDeclarations<DelegateDeclarationSyntax>(type)[0];
        Location TypeLocation = Declaration.Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Declaration.Identifier);

        SupportRules.CheckModifiers(Declaration.Modifiers, [], type);
        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        CheckDelegateSignature(type, Declaration);

        DafnyWriter Writer = new();
        string Name = Names.GetTypeName(type, IdentifierKind.Trait, TypeLocation);
        List<ITypeParameterSymbol> TypeParameterList = TypeRules.GetAllTypeParameters(type);

        Writer.WriteText($"trait {Name}", NameCounterpart);

        if (TypeParameterList.Count > 0)
        {
            Writer.Write("<", NameCounterpart);

            for (int i = 0; i < TypeParameterList.Count; i++)
            {
                if (i > 0)
                    Writer.WriteText(", ", NameCounterpart);

                TypeParameters.WriteTypeParameter(Writer, TypeParameterList[i], TypeParameterList[i].ContainingSymbol.Equals(type, SymbolEqualityComparer.Default) ? null : NameCounterpart);
            }

            Writer.Write(">", NameCounterpart);
        }

        Writer.WriteText(" extends object", NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        Closures.WriteClosureInvokeHeader(Writer, type, NameCounterpart);
        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();

        FileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // A delegate type has no variant type parameter, and its Invoke method has no ref, out or in parameter and doesn't return by reference.
    private static void CheckDelegateSignature(INamedTypeSymbol type, DelegateDeclarationSyntax declaration)
    {
        if (type.TypeParameters.FirstOrDefault(p => p.Variance != VarianceKind.None) is ITypeParameterSymbol Variant)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The type parameter {Variant.Name} of the delegate type {type.ToDisplayString()} is variant.", declaration.Identifier.GetLocation());

        IMethodSymbol Invoke = type.DelegateInvokeMethod ?? throw new System.InvalidOperationException($"The delegate type {type.ToDisplayString()} has no Invoke method.");

        if (Invoke.ReturnsByRef || Invoke.ReturnsByRefReadonly || Invoke.Parameters.Any(p => p.RefKind != RefKind.None))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The delegate type {type.ToDisplayString()} has ref, out or in parameters, or returns by reference.", declaration.Identifier.GetLocation());
    }
}
