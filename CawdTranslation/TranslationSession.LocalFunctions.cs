namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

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

    // A call of a local function: <<#type>>.<<#name>> for a static one, with the type parameters of the containing method and of the local functions that contain it,
    // followed by its own type arguments, and the captured variables after the arguments.
    private void WriteLocalFunctionCall(DafnyWriter writer, IMethodSymbol localFunction, SyntaxNode syntax, System.Collections.Immutable.ImmutableArray<IArgumentOperation> arguments)
    {
        IMethodSymbol LocalFunction = localFunction.OriginalDefinition;
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(syntax);
        Location CallLocation = syntax.GetLocation();

        if (Captures.IsStaticLocalFunction(LocalFunction))
            Parts.WriteStaticPrefix(writer, LocalFunction.ContainingType, NameCounterpart, CallLocation);

        writer.Write(Names.GetLocalFunctionName(LocalFunction), NameCounterpart);

        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<ITypeParameterSymbol> EnclosingList = [.. TypeParameterList.Take(TypeParameterList.Count - LocalFunction.TypeParameters.Length)];

        SupportRules.CheckStringTypeArguments(localFunction.TypeParameters, localFunction.TypeArguments, CallLocation);

        if (EnclosingList.Count > 0 || !localFunction.TypeArguments.IsEmpty)
        {
            writer.Write("<", NameCounterpart);
            writer.WriteText(string.Join(", ", EnclosingList.Select(p => Names.GetTypeParameterName(p, CallLocation))), NameCounterpart);

            for (int i = 0; i < localFunction.TypeArguments.Length; i++)
            {
                if (i > 0 || EnclosingList.Count > 0)
                    writer.WriteText(", ", NameCounterpart);

                Types.WriteType(writer, localFunction.TypeArguments[i], NameCounterpart, CallLocation);
            }

            writer.Write(">", NameCounterpart);
        }

        WriteArguments(writer, arguments, NameCounterpart, extraNames: [.. Captures.GetCapturedVariables(LocalFunction).Select(Names.GetVariableName)]);
    }
}
