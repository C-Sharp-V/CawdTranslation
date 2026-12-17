namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates local functions to methods of the type that contains the member where they are declared, with their captured variables as added parameters (see the Local Function Statement section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Writes the method of a local function: [static] method <c>&lt;&lt;#name&gt;&gt;&lt;&lt;typeParameters&gt;&gt;(&lt;&lt;parameters&gt;&gt;, &lt;&lt;captured&gt;&gt;)</c>, with its body.
    /// </summary>
    /// <param name="writer">The writer of the type.</param>
    /// <param name="syntax">The local function.</param>
    private void WriteLocalFunction(DafnyWriter writer, LocalFunctionStatementSyntax syntax)
    {
        IMethodSymbol LocalFunction = Sources.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax) ?? throw new InvalidOperationException($"The local function {syntax.Identifier} has no symbol.");
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], LocalFunction);
        SupportRules.CheckAttributes(LocalFunction, AttributeTarget.Other);

        if (LocalFunction.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of the local function {LocalFunction.Name} is not supported.", syntax.ReturnType.GetLocation());

        bool IsThrowing = Analysis.CanThrow(LocalFunction);
        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<(string Name, ITypeSymbol Type, Counterpart Counterpart)> CapturedList = [.. Captures.GetCapturedVariables(LocalFunction).Select(p => (Names.GetVariableName(p), GetMemberTypeOfVariable(p), NameCounterpart))];

        writer.WriteLine();

        if (Captures.IsStaticLocalFunction(LocalFunction))
        {
            writer.Write("static", NameCounterpart);
            writer.WriteSpace();
        }

        writer.Write("method", NameCounterpart);
        writer.WriteSpace();
        writer.Write(Names.GetLocalFunctionName(LocalFunction), NameCounterpart);

        if (TypeParameterList.Count > 0)
        {
            writer.Write("<", NameCounterpart);

            for (int i = 0; i < TypeParameterList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", NameCounterpart);

                TypeParameters.WriteTypeParameter(writer, TypeParameterList[i], addedCounterpart: NameCounterpart);
            }

            writer.Write(">", NameCounterpart);
        }

        ParameterLists.WriteParameters(writer, LocalFunction, syntax.ParameterList, CapturedList);
        WriteReturns(writer, TypeRules.GetResultType(LocalFunction), DeclarationRules.GetReferenceParameters(LocalFunction), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), IsThrowing);
        writer.WriteLine();
        Contracts.WriteFrameWithContracts(writer, LocalFunction, NameCounterpart, IsThrowing);
        WriteBody(writer, LocalFunction, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    private static ITypeSymbol GetMemberTypeOfVariable(ISymbol variable)
        => variable is ILocalSymbol Local ? Local.Type : ((IParameterSymbol)variable).Type;
}
