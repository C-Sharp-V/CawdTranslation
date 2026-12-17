namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the delegate types declared in a compilation to traits, whose values are closures (see the Delegate Types section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="closures">Translates closures to classes.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
internal sealed class DelegateWriter(DafnyNames names, TypeParameterWriter typeParameters, ClosureWriter closures, List<DafnyFile> fileList)
{
    /// <summary>
    /// Translates a delegate type.
    /// </summary>
    /// <param name="type">The delegate type.</param>
    /// <exception cref="UnsupportedException">The delegate type is not supported.</exception>
    public void TranslateDelegate(INamedTypeSymbol type)
    {
        DelegateDeclarationSyntax Declaration = DeclarationRules.GetDeclarations<DelegateDeclarationSyntax>(type)[0];
        Location TypeLocation = Declaration.Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Declaration.Identifier);

        SupportRules.CheckModifiers(Declaration.Modifiers, [], type);
        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        CheckDelegateSignature(type, Declaration);

        DafnyWriter Writer = new();
        string Name = names.GetTypeName(type, IdentifierKind.Trait, TypeLocation);
        List<ITypeParameterSymbol> TypeParameterList = TypeRules.GetAllTypeParameters(type);

        Writer.WriteText($"trait {Name}", NameCounterpart);

        if (TypeParameterList.Count > 0)
        {
            Writer.Write("<", NameCounterpart);

            for (int i = 0; i < TypeParameterList.Count; i++)
            {
                if (i > 0)
                    Writer.WriteText(", ", NameCounterpart);

                typeParameters.WriteTypeParameter(Writer, TypeParameterList[i], TypeParameterList[i].ContainingSymbol.Equals(type, SymbolEqualityComparer.Default) ? null : NameCounterpart);
            }

            Writer.Write(">", NameCounterpart);
        }

        Writer.WriteText(" extends object", NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();
        closures.WriteClosureInvokeHeader(Writer, type, NameCounterpart);
        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();

        fileList.Add(Writer.ToFile($"{Name}.dfy"));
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
