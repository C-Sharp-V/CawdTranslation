namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates methods, their parameters and their frame (see the Method, Parameters and Throwing Methods sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private void WriteMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        CheckMethod(method, syntax);

        IMethodSymbol? Signature = GetAnnotationSignature(method);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(method)), method.Name, NameLocation);

        if (Analysis.IsPureMethod(method))
        {
            WritePureMethod(writer, method, syntax, Name, NameCounterpart);
            return;
        }

        bool IsThrowing = Analysis.CanThrow(method);

        if (method.IsAbstract)
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
            return;
        }

        if (method.IsVirtual || method.IsOverride || Signature is not null)
        {
            string ImplementationName = Names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(method), method.Name, NameLocation);

            if (Signature is not null)
            {
                WriteAnnotationDispatcher(writer, method, syntax, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            }
            else
            {
                WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
                WriteDispatcherBody(writer, method, ImplementationName, NameCounterpart, IsThrowing);
            }

            writer.WriteLine();
            WriteMethodHeader(writer, method, syntax, ImplementationName, NameCounterpart, IsThrowing);
        }
        else
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
        }

        WriteBody(writer, method, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    private static void CheckMethod(IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.VirtualKeyword, SyntaxKind.OverrideKeyword, SyntaxKind.SealedKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.ExternKeyword, SyntaxKind.PartialKeyword], method);
        SupportRules.CheckAttributes(method, AttributeTarget.Other);

        foreach (AttributeData Attribute in method.GetReturnTypeAttributes())
            if (Attribute.AttributeClass is not INamedTypeSymbol Class || !AttributeRules.IsIgnored(Class, AttributeTarget.Other))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAttribute, $"The attribute {Attribute.AttributeClass?.ToDisplayString()} is not supported.", Attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? syntax.GetLocation(), Attribute.AttributeClass);

        if (syntax.ExplicitInterfaceSpecifier is not null)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (method.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of {method.ToDisplayString()} is not supported.", syntax.ReturnType.GetLocation());

        if (method.IsPartialDefinition || method.PartialImplementationPart is not null || method.PartialDefinitionPart is not null)
            throw UnsupportedException.Create(UnsupportedCode.PartialMethod, $"The partial method {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (!method.IsAbstract && syntax.Body is null && syntax.ExpressionBody is null)
            throw UnsupportedException.Create(UnsupportedCode.MethodWithoutBody, $"The method {method.ToDisplayString()} has no body.", syntax.Identifier.GetLocation());
    }

    // method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>), followed by the frame clause.
    private void WriteMethodHeader(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax, string name, Counterpart nameCounterpart, bool isThrowing)
    {
        if (method.IsStatic)
        {
            writer.Write("static", nameCounterpart);
            writer.WriteSpace();
        }

        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        WriteParameters(writer, method, syntax.ParameterList);
        WriteReturns(writer, TypeRules.GetResultType(method), DeclarationRules.GetReferenceParameters(method), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), isThrowing);
        writer.WriteLine();
        WriteFrameWithContracts(writer, method, nameCounterpart, isThrowing);
    }

    private void WriteMethodTypeParameters(DafnyWriter writer, IMethodSymbol method, TypeParameterListSyntax? syntax, Counterpart nameCounterpart)
    {
        List<NullableForm> FormList = Analysis.GetNullableForms(method, DeclarationRules.GetLocation(method));

        if (method.TypeParameters.IsEmpty && FormList.Count == 0)
            return;

        // The type parameters of a method whose root is declared in the framework have no bounds.
        bool HasBounds = !Names.GetRootMethod(method).DeclaringSyntaxReferences.IsEmpty;

        writer.Write("<", syntax is null ? nameCounterpart : Counterpart.Of(syntax.LessThanToken));

        for (int i = 0; i < method.TypeParameters.Length; i++)
        {
            if (i > 0)
            {
                writer.Write(",", syntax is null ? nameCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            if (HasBounds)
                TypeParameters.WriteTypeParameter(writer, method.TypeParameters[i], addedCounterpart: null);
            else
                writer.Write(Names.GetTypeParameterName(method.TypeParameters[i], DeclarationRules.GetLocation(method.TypeParameters[i])), CounterpartRules.CounterpartOf(method.TypeParameters[i]));
        }

        BodyText.WriteNullableForms(writer, FormList, nameCounterpart, isFirst: method.TypeParameters.IsEmpty);
        writer.Write(">", syntax is null ? nameCounterpart : Counterpart.Of(syntax.GreaterThanToken));
    }

    /// <summary>
    /// Writes the parameters of a method or a constructor, in parentheses. An <see langword="out"/> parameter is left out, and a <see langword="ref"/> parameter is written with the name of its incoming value (see the Reference Parameters section).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method or the constructor.</param>
    /// <param name="syntax">The parameter list in the source, or <see langword="null"/> for an implicit constructor.</param>
    /// <param name="extraParameters">The parameters added after those of the method, such as the members of an initializer constructor, if any.</param>
    /// <param name="typeSource">The method whose parameter types are written instead of those of the method, such as the method that it implements, if any.</param>
    /// <exception cref="UnsupportedException">A parameter has a modifier that is not supported.</exception>
    private void WriteParameters(DafnyWriter writer, IMethodSymbol method, ParameterListSyntax? syntax, List<(string Name, ITypeSymbol Type, Counterpart Counterpart)>? extraParameters = null, IMethodSymbol? typeSource = null)
    {
        Counterpart ListCounterpart = syntax is null ? CounterpartRules.CounterpartOf(method.ContainingType) : Counterpart.Of(syntax.OpenParenToken);
        bool IsFirst = true;

        writer.Write("(", ListCounterpart);

        for (int i = 0; i < method.Parameters.Length; i++)
        {
            IParameterSymbol Parameter = method.Parameters[i];

            CheckParameter(method, Parameter);

            if (Parameter.RefKind == RefKind.Out)
                continue;

            if (!IsFirst)
            {
                writer.Write(",", syntax is null ? ListCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            IsFirst = false;
            WriteParameter(writer, Parameter, syntax?.Parameters[i], typeSource?.Parameters[i].Type ?? Parameter.Type);
        }

        foreach ((string Name, ITypeSymbol Type, Counterpart Counterpart) in extraParameters ?? [])
        {
            if (!IsFirst)
                writer.WriteText(", ", Counterpart);

            IsFirst = false;
            writer.Write(Name, Counterpart);
            writer.WriteText(": ", Counterpart);
            Types.WriteType(writer, Type, Counterpart, Location.None);
        }

        writer.Write(")", syntax is null ? ListCounterpart : Counterpart.Of(syntax.CloseParenToken));
    }

    // A constructor cannot have out or ref parameters, since a Dafny constructor has no return values.
    private static void CheckParameter(IMethodSymbol method, IParameterSymbol parameter)
    {
        Location ParameterLocation = DeclarationRules.GetLocation(parameter);

        // The attributes of a parameter without source, such as those that the compiler emits for nullable annotations, are not written by the developer.
        if (!parameter.DeclaringSyntaxReferences.IsEmpty)
            SupportRules.CheckAttributes(parameter, AttributeTarget.Parameter);

        // An out parameter is implicitly scoped. The scoped modifier of a span only restricts where the span escapes, and is ignored.
        if ((parameter.ScopedKind != ScopedKind.None && parameter.RefKind != RefKind.Out && !SpanWriter.IsScopedSpan(parameter)) || (parameter.IsParams && !TypeRules.IsSupportedParamsType(parameter.Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The modifier of the parameter {parameter.Name} is not supported.", ParameterLocation);

        if (method.MethodKind == MethodKind.Constructor && DeclarationRules.IsReferenceParameter(parameter))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The {(parameter.RefKind == RefKind.Out ? "out" : "ref")} parameter {parameter.Name} of the constructor {method.ToDisplayString()} is not supported.", ParameterLocation);
    }

    private void WriteParameter(DafnyWriter writer, IParameterSymbol parameter, ParameterSyntax? syntax, ITypeSymbol type)
    {
        Counterpart NameCounterpart = syntax is null ? CounterpartRules.CounterpartOf(parameter) : Counterpart.Of(syntax.Identifier);

        writer.Write(parameter.RefKind == RefKind.Ref ? Names.GetIncomingName(parameter) : Names.GetParameterName(parameter), NameCounterpart);
        writer.Write(":", NameCounterpart);
        writer.WriteSpace();

        Counterpart TypeCounterpart = syntax?.Type is TypeSyntax Type ? Counterpart.Of(Type) : NameCounterpart;

        // A sequence parameter is the sequence of its argument, evaluated at the call.
        if (Analysis.IsSequenceParameter(parameter) && type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] })
            Sequences.WriteSequenceParameterType(writer, ElementType, TypeCounterpart, DeclarationRules.GetLocation(parameter));
        else
            Types.WriteType(writer, type, TypeCounterpart, DeclarationRules.GetLocation(parameter));
    }

    // A method that can throw returns an Outcome, of () if the C# method returns void, or of a tuple with the values of its out and ref parameters.
    // A method that cannot throw returns the values of its out and ref parameters after its result.
    private void WriteReturns(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location, bool isThrowing)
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

    private void WriteOutcomeType(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location)
    {
        bool IsTuple = referenceParameters.Count > 0;

        writer.WriteText("result: Outcome<", counterpart);

        if (IsTuple)
            writer.Write("(", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            Types.WriteType(writer, returnType, counterpart, location);

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            writer.WriteText(", ", counterpart);
            Types.WriteType(writer, Parameter.Type, CounterpartRules.CounterpartOf(Parameter), DeclarationRules.GetLocation(Parameter));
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
            Types.WriteType(writer, returnType, counterpart, location);
            IsFirst = false;
        }

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            Counterpart ParameterCounterpart = CounterpartRules.CounterpartOf(Parameter);

            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            writer.Write(Names.GetParameterName(Parameter), ParameterCounterpart);
            writer.WriteText(": ", ParameterCounterpart);
            Types.WriteType(writer, Parameter.Type, ParameterCounterpart, DeclarationRules.GetLocation(Parameter));
        }
    }

    // The dispatcher method only calls the implementation method, which has the same type parameters and parameters, and returns its return values.
    private void WriteDispatcherBody(DafnyWriter writer, IMethodSymbol method, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        List<string> TargetList = [];

        if (isThrowing || TypeRules.GetResultType(method) is not null)
            TargetList.Add("result");

        if (!isThrowing)
            TargetList.AddRange(DeclarationRules.GetReferenceParameters(method).Select(Names.GetParameterName));

        IEnumerable<string> Arguments = method.Parameters.Where(p => p.RefKind != RefKind.Out).Select(p => p.RefKind == RefKind.Ref ? Names.GetIncomingName(p) : Names.GetParameterName(p));

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (TargetList.Count > 0)
            writer.WriteText($"{string.Join(", ", TargetList)} := ", nameCounterpart);

        writer.Write(implementationName, nameCounterpart);

        if (!method.TypeParameters.IsEmpty)
            writer.WriteText($"<{string.Join(", ", method.TypeParameters.Select(p => Names.GetTypeParameterName(p, DeclarationRules.GetLocation(p))))}>", nameCounterpart);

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
    /// <param name="statements">The statements of the block body to translate.</param>
    /// <param name="expressionBody">The expression body, if any.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <param name="prologue">Writes statements before the body, such as the initialization of the static fields before the body of a static constructor.</param>
    /// <exception cref="UnsupportedException">A statement is not supported.</exception>
    private void WriteBody(DafnyWriter writer, IMethodSymbol method, BlockSyntax? body, IEnumerable<StatementSyntax> statements, ArrowExpressionClauseSyntax? expressionBody, Counterpart nameCounterpart, bool isThrowing, Action<BodyContext>? prologue = null)
    {
        List<IParameterSymbol> ReferenceParameters = method.MethodKind == MethodKind.Constructor ? [] : DeclarationRules.GetReferenceParameters(method);
        bool ReturnsVoid = method.MethodKind == MethodKind.Constructor ? method.ReturnsVoid : TypeRules.GetResultType(method) is null;
        Counterpart OpenCounterpart = body is not null ? Counterpart.Of(body.OpenBraceToken) : expressionBody is not null ? Counterpart.Of(expressionBody.ArrowToken) : nameCounterpart;
        Counterpart CloseCounterpart = body is not null ? Counterpart.Of(body.CloseBraceToken) : OpenCounterpart;

        Progress.Report();
        writer.Write("{", OpenCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteReferenceParameterPrologue(writer, ReferenceParameters, isThrowing);

        BodyContext Context = new(writer, method, isThrowing, ReferenceParameters);

        WritePrologue(Context, prologue);

        if (isThrowing && ReturnsVoid && ReferenceParameters.Count == 0)
        {
            writer.WriteText("result := Normal(());", nameCounterpart);
            writer.WriteLine();
        }

        WriteBodyStatements(Context, body is null ? null : statements, expressionBody);

        // A constructor of a structure builds the value of the structure from the local variables of its fields.
        if (Context.StructureValue is string StructureValue)
        {
            writer.WriteText($"result := {StructureValue};", CloseCounterpart);
            writer.WriteLine();
        }

        // With out and ref parameters, the normal result of a void method is assigned when the body completes, since it includes their final values.
        if (isThrowing && ReturnsVoid && ReferenceParameters.Count > 0)
        {
            writer.WriteText($"result := Normal(((), {string.Join(", ", ReferenceParameters.Select(Names.GetParameterName))}));", CloseCounterpart);
            writer.WriteLine();
        }

        writer.Unindent();
        writer.Write("}", CloseCounterpart);
        writer.WriteLine();

        // The local functions declared in the body are methods of the same type, written after the member.
        foreach (LocalFunctionStatementSyntax LocalFunction in Context.LocalFunctionList)
            WriteLocalFunction(writer, LocalFunction);
    }

    // The prologue is written with the context as the current body, so that its hoisted parts are written before it.
    private void WritePrologue(BodyContext context, Action<BodyContext>? prologue)
    {
        BodyContext? Previous = State.CurrentBody;
        State.CurrentBody = context;

        try
        {
            prologue?.Invoke(context);
        }
        finally
        {
            State.CurrentBody = Previous;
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

            writer.Write(Names.GetParameterName(Parameter), ParameterCounterpart);

            if (isThrowing)
            {
                writer.WriteText(": ", ParameterCounterpart);
                Types.WriteType(writer, Parameter.Type, ParameterCounterpart, DeclarationRules.GetLocation(Parameter));
            }

            if (IsRef)
            {
                writer.WriteText(" := ", ParameterCounterpart);
                writer.Write(Names.GetIncomingName(Parameter), ParameterCounterpart);
            }

            writer.Write(";", ParameterCounterpart);
            writer.WriteLine();
        }
    }
}
