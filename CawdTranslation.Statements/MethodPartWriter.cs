namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare (see the Methods section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="captures">Finds what local functions capture.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="statements">Translates statements.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="objectFacts">Writes what the contract helpers on objects need.</param>
/// <param name="progress">Reports the progress of the translation.</param>
internal sealed class MethodPartWriter(SourceCompilations sources, DafnyNames names, MethodAnalysis analysis, TypeWriter types, TranslationState state, TypeParameterWriter typeParameters, LocalFunctionCaptures captures, ContractWriter contracts, ParameterWriter parameterLists, StatementWriter statements, MutableInvariantWriter mutableInvariants, ObjectFactWriter objectFacts, TranslationProgress progress)
{
    /// <summary>
    /// Writes the type parameters of a method, followed by those of its nullable forms.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="syntax">The type parameters in the source, or <see langword="null"/> if they are implicit.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the method.</param>
    /// <exception cref="UnsupportedException">A constraint is not supported.</exception>
    public void WriteMethodTypeParameters(DafnyWriter writer, IMethodSymbol method, TypeParameterListSyntax? syntax, Counterpart nameCounterpart)
    {
        List<NullableForm> FormList = analysis.GetNullableForms(method, DeclarationRules.GetLocation(method));

        if (method.TypeParameters.IsEmpty && FormList.Count == 0)
            return;

        // The type parameters of a method whose root is declared in the framework have no bounds.
        bool HasBounds = !names.GetRootMethod(method).DeclaringSyntaxReferences.IsEmpty;

        writer.Write("<", syntax is null ? nameCounterpart : Counterpart.Of(syntax.LessThanToken));

        for (int i = 0; i < method.TypeParameters.Length; i++)
        {
            if (i > 0)
            {
                writer.Write(",", syntax is null ? nameCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            if (HasBounds)
                typeParameters.WriteTypeParameter(writer, method.TypeParameters[i], addedCounterpart: null);
            else
                writer.Write(names.GetTypeParameterName(method.TypeParameters[i], DeclarationRules.GetLocation(method.TypeParameters[i])), CounterpartRules.CounterpartOf(method.TypeParameters[i]));
        }

        BodyText.WriteNullableForms(writer, FormList, nameCounterpart, isFirst: method.TypeParameters.IsEmpty);
        writer.Write(">", syntax is null ? nameCounterpart : Counterpart.Of(syntax.GreaterThanToken));
    }

    /// <summary>
    /// Writes the return values of a method: an <c>Outcome</c> for a method that can throw, and the result followed by the values of the <see langword="out"/> and <see langword="ref"/> parameters otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="returnType">The type of the result, or <see langword="null"/> if there is none.</param>
    /// <param name="referenceParameters">The <see langword="out"/> and <see langword="ref"/> parameters.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <exception cref="UnsupportedException">The type of a return value is not supported.</exception>
    /// <remarks>
    /// A method that can throw returns an Outcome, of () if the C# method returns void, or of a tuple with the values of its out and ref parameters.
    /// A method that cannot throw returns the values of its out and ref parameters after its result.
    /// </remarks>
    public void WriteReturns(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location, bool isThrowing)
    {
        if (returnType is null && !isThrowing && referenceParameters.Count == 0)
            return;

        writer.WriteSpace();
        writer.WriteText("returns (", counterpart);

        if (isThrowing)
            WriteOutcomeType(writer, returnType, referenceParameters, counterpart, location);
        else
            WriteReturnValues(writer, returnType, referenceParameters, counterpart, location);

        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the body of a dispatcher method, which only calls the implementation method, with the same type parameters and parameters, and returns its return values.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="implementationName">The name of the implementation method.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the method.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    public void WriteDispatcherBody(DafnyWriter writer, IMethodSymbol method, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        List<string> TargetList = [];

        if (isThrowing || TypeRules.GetResultType(method) is not null)
            TargetList.Add("result");

        if (!isThrowing)
            TargetList.AddRange(DeclarationRules.GetReferenceParameters(method).Select(names.GetParameterName));

        IEnumerable<string> Arguments = method.Parameters.Where(p => p.RefKind != RefKind.Out).Select(p => p.RefKind == RefKind.Ref ? names.GetIncomingName(p) : names.GetParameterName(p));

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (TargetList.Count > 0)
            writer.WriteText($"{string.Join(", ", TargetList)} := ", nameCounterpart);

        writer.Write(implementationName, nameCounterpart);

        if (!method.TypeParameters.IsEmpty)
            writer.WriteText($"<{string.Join(", ", method.TypeParameters.Select(p => names.GetTypeParameterName(p, DeclarationRules.GetLocation(p))))}>", nameCounterpart);

        writer.WriteText($"({string.Join(", ", Arguments)});", nameCounterpart);
        writer.WriteLine();

        if (TargetList.Count > 0)
        {
            writer.WriteText("return;", nameCounterpart);
            writer.WriteLine();
        }

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the body of a method, of an accessor or of a constructor body method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method, the accessor or the constructor.</param>
    /// <param name="body">The block body, if any.</param>
    /// <param name="bodyStatements">The statements of the block body to translate.</param>
    /// <param name="expressionBody">The expression body, if any.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <param name="prologue">Writes statements before the body, such as the initialization of the static fields before the body of a static constructor.</param>
    /// <param name="prologueNodes">The code translated by <paramref name="prologue"/>, if any.</param>
    /// <param name="isFirstBody">Whether the member is a constructor whose body method is called first, on an instance that no check has covered.</param>
    /// <exception cref="UnsupportedException">A statement is not supported.</exception>
    public void WriteBody(DafnyWriter writer, IMethodSymbol method, BlockSyntax? body, IEnumerable<StatementSyntax> bodyStatements, ArrowExpressionClauseSyntax? expressionBody, Counterpart nameCounterpart, bool isThrowing, Action<BodyContext>? prologue = null, IEnumerable<SyntaxNode>? prologueNodes = null, bool isFirstBody = false)
    {
        List<IParameterSymbol> ReferenceParameters = method.MethodKind == MethodKind.Constructor ? [] : DeclarationRules.GetReferenceParameters(method);
        bool HasNormalResult = isThrowing && ReturnsNoValue(method);
        Counterpart OpenCounterpart = GetOpenCounterpart(body, expressionBody, nameCounterpart);
        Counterpart CloseCounterpart = body is not null ? Counterpart.Of(body.CloseBraceToken) : OpenCounterpart;

        progress.Report();
        writer.Write("{", OpenCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteReferenceParameterPrologue(writer, ReferenceParameters, isThrowing);

        BodyContext Context = new(writer, method, isThrowing, ReferenceParameters);
        List<StatementSyntax> StatementList = [.. bodyStatements];
        List<SyntaxNode> NodeList = GetTranslatedNodes(prologueNodes, StatementList, expressionBody);

        mutableInvariants.StartBody(Context, HasThis(method), NodeList, nameCounterpart, isFirstBody);
        objectFacts.StartBody(Context, NodeList, nameCounterpart);
        WritePrologue(Context, prologue);

        if (HasNormalResult && ReferenceParameters.Count == 0)
        {
            writer.WriteText("result := Normal(());", nameCounterpart);
            writer.WriteLine();
        }

        statements.WriteBodyStatements(Context, body is null ? null : StatementList, expressionBody);
        Context.Checks?.WriteExitCheck();
        WriteFinalResult(Context, HasNormalResult ? ReferenceParameters : [], CloseCounterpart);
        writer.Unindent();
        writer.Write("}", CloseCounterpart);
        writer.WriteLine();

        // The local functions declared in the body are methods of the same type, written after the member.
        foreach (LocalFunctionStatementSyntax LocalFunction in Context.LocalFunctionList)
            WriteLocalFunction(writer, LocalFunction);
    }

    private static bool ReturnsNoValue(IMethodSymbol method)
        => method.MethodKind == MethodKind.Constructor ? method.ReturnsVoid : TypeRules.GetResultType(method) is null;

    private static List<SyntaxNode> GetTranslatedNodes(IEnumerable<SyntaxNode>? prologueNodes, List<StatementSyntax> statementList, ArrowExpressionClauseSyntax? expressionBody)
    {
        List<SyntaxNode> NodeList = [.. prologueNodes ?? [], .. statementList];

        if (expressionBody is not null)
            NodeList.Add(expressionBody);

        return NodeList;
    }

    private static Counterpart GetOpenCounterpart(BlockSyntax? body, ArrowExpressionClauseSyntax? expressionBody, Counterpart nameCounterpart)
        => body is not null ? Counterpart.Of(body.OpenBraceToken) :
           expressionBody is not null ? Counterpart.Of(expressionBody.ArrowToken) :
           nameCounterpart;

    // The results that depend on the end of the body.
    private void WriteFinalResult(BodyContext context, List<IParameterSymbol> finalParameters, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;

        // A constructor of a structure builds the value of the structure from the local variables of its fields.
        if (context.StructureValue is string StructureValue)
        {
            Writer.WriteText($"result := {StructureValue};", counterpart);
            Writer.WriteLine();
        }

        // With out and ref parameters, the normal result of a void method is assigned when the body completes, since it includes their final values.
        if (finalParameters.Count > 0)
        {
            Writer.WriteText($"result := Normal(((), {string.Join(", ", finalParameters.Select(names.GetParameterName))}));", counterpart);
            Writer.WriteLine();
        }
    }

    /// <summary>
    /// Writes a prologue with the context as the current body, so that its hoisted parts are written before it.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="prologue">Writes the prologue, or <see langword="null"/> if there is none.</param>
    public void WritePrologue(BodyContext context, Action<BodyContext>? prologue)
    {
        BodyContext? Previous = state.CurrentBody;
        state.CurrentBody = context;

        try
        {
            prologue?.Invoke(context);
        }
        finally
        {
            state.CurrentBody = Previous;
        }
    }

    /// <summary>
    /// Writes the header of the method of an accessor.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="accessor">The accessor.</param>
    /// <param name="name">The name of the method.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the property.</param>
    /// <param name="isThrowing">Whether the accessor can throw.</param>
    /// <exception cref="UnsupportedException">The type of the property is not supported.</exception>
    public void WriteAccessorHeader(DafnyWriter writer, IMethodSymbol accessor, string name, Counterpart nameCounterpart, bool isThrowing)
    {
        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        parameterLists.WriteParameters(writer, accessor, syntax: null);
        WriteReturns(writer, TypeRules.GetResultType(accessor), referenceParameters: [], nameCounterpart, DeclarationRules.GetLocation(accessor), isThrowing);
        writer.WriteLine();
        contracts.WriteFrameWithContracts(writer, accessor, nameCounterpart, isThrowing);
    }

    private void WriteLocalFunction(DafnyWriter writer, LocalFunctionStatementSyntax syntax)
    {
        IMethodSymbol LocalFunction = sources.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax) ?? throw new InvalidOperationException($"The local function {syntax.Identifier} has no symbol.");
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], LocalFunction);
        SupportRules.CheckAttributes(LocalFunction, AttributeTarget.Other);

        if (LocalFunction.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of the local function {LocalFunction.Name} is not supported.", syntax.ReturnType.GetLocation());

        bool IsThrowing = analysis.CanThrow(LocalFunction);
        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<(string Name, ISymbol Variable, ITypeSymbol Type, Counterpart Counterpart)> CapturedList = [.. captures.GetCapturedVariables(LocalFunction).Select(p => (names.GetVariableName(p), p, GetMemberTypeOfVariable(p), NameCounterpart))];

        writer.WriteLine();

        if (captures.IsStaticLocalFunction(LocalFunction))
        {
            writer.Write("static", NameCounterpart);
            writer.WriteSpace();
        }

        writer.Write("method", NameCounterpart);
        writer.WriteSpace();
        writer.Write(names.GetLocalFunctionName(LocalFunction), NameCounterpart);

        if (TypeParameterList.Count > 0)
        {
            writer.Write("<", NameCounterpart);

            for (int i = 0; i < TypeParameterList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", NameCounterpart);

                typeParameters.WriteTypeParameter(writer, TypeParameterList[i], addedCounterpart: NameCounterpart);
            }

            writer.Write(">", NameCounterpart);
        }

        parameterLists.WriteParameters(writer, LocalFunction, syntax.ParameterList, CapturedList);
        WriteReturns(writer, TypeRules.GetResultType(LocalFunction), DeclarationRules.GetReferenceParameters(LocalFunction), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), IsThrowing);
        writer.WriteLine();
        contracts.WriteFrameWithContracts(writer, LocalFunction, NameCounterpart, IsThrowing);
        WriteBody(writer, LocalFunction, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    // A local function that doesn't use this is a static method.
    private bool HasThis(IMethodSymbol method)
        => method.MethodKind == MethodKind.LocalFunction ? !captures.IsStaticLocalFunction(method) : !method.IsStatic;

    private static ITypeSymbol GetMemberTypeOfVariable(ISymbol variable)
        => variable is ILocalSymbol Local ? Local.Type : ((IParameterSymbol)variable).Type;

    private void WriteOutcomeType(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location)
    {
        bool IsTuple = referenceParameters.Count > 0;

        writer.WriteText("result: Outcome<", counterpart);

        if (IsTuple)
            writer.Write("(", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            types.WriteType(writer, returnType, counterpart, location);

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            writer.WriteText(", ", counterpart);
            types.WriteType(writer, Parameter.Type, CounterpartRules.CounterpartOf(Parameter), DeclarationRules.GetLocation(Parameter));
        }

        if (IsTuple)
            writer.Write(")", counterpart);

        writer.Write(">", counterpart);
    }

    private void WriteReturnValues(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location)
    {
        bool IsFirst = true;

        if (returnType is not null)
        {
            writer.WriteText("result: ", counterpart);
            types.WriteType(writer, returnType, counterpart, location);
            IsFirst = false;
        }

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            Counterpart ParameterCounterpart = CounterpartRules.CounterpartOf(Parameter);

            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            writer.Write(names.GetParameterName(Parameter), ParameterCounterpart);
            writer.WriteText(": ", ParameterCounterpart);
            types.WriteType(writer, Parameter.Type, ParameterCounterpart, DeclarationRules.GetLocation(Parameter));
        }
    }

    // In a method that cannot throw, a ref parameter is a return value initialized with its incoming value. In a method that can throw, out and ref parameters
    // are local variables.
    private void WriteReferenceParameterPrologue(DafnyWriter writer, List<IParameterSymbol> referenceParameters, bool isThrowing)
    {
        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            Counterpart ParameterCounterpart = CounterpartRules.CounterpartOf(Parameter);
            bool IsRef = Parameter.RefKind == RefKind.Ref;

            if (!isThrowing && !IsRef)
                continue;

            if (isThrowing)
                writer.WriteText("var ", ParameterCounterpart);

            writer.Write(names.GetParameterName(Parameter), ParameterCounterpart);

            if (isThrowing)
            {
                writer.WriteText(": ", ParameterCounterpart);
                types.WriteType(writer, Parameter.Type, ParameterCounterpart, DeclarationRules.GetLocation(Parameter));
            }

            if (IsRef)
            {
                writer.WriteText(" := ", ParameterCounterpart);
                writer.Write(names.GetIncomingName(Parameter), ParameterCounterpart);
            }

            writer.Write(";", ParameterCounterpart);
            writer.WriteLine();
        }
    }
}
