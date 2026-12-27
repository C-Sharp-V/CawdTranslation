namespace CSharpV.Cawd.Translation;

using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates methods (see the Methods and Pure Methods sections of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="annotationSignatures">Finds the methods that have a dispatcher.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="functions">Translates the parts of the functions of pure getters and pure methods.</param>
/// <param name="dispatchers">Translates the dispatchers of the members whose types differ in nullable annotations from those of the member they override or implement.</param>
internal sealed class MethodWriter(DafnyNames names, MethodAnalysis analysis, ContractWriter contracts, AnnotationSignatures annotationSignatures, ParameterWriter parameterLists, MethodPartWriter methodParts, FunctionWriter functions, DispatcherWriter dispatchers)
{
    /// <summary>
    /// Writes a method: a function for a pure method, and a method, with its dispatcher if it needs one, otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="syntax">The declaration of the method.</param>
    /// <exception cref="UnsupportedException">The method is not supported.</exception>
    public void WriteMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        CheckMethod(method, syntax);

        IMethodSymbol? Signature = annotationSignatures.GetAnnotationSignature(method);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(method)), method.Name, NameLocation);

        if (analysis.IsPureMethod(method))
        {
            WritePureMethod(writer, method, syntax, Name, NameCounterpart);
            return;
        }

        bool IsThrowing = analysis.CanThrow(method);

        if (method.IsAbstract)
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
            return;
        }

        if (method.IsVirtual || method.IsOverride || Signature is not null)
        {
            string ImplementationName = names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(method), method.Name, NameLocation);

            if (Signature is not null)
            {
                dispatchers.WriteAnnotationDispatcher(writer, method, syntax, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            }
            else
            {
                WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
                methodParts.WriteDispatcherBody(writer, method, ImplementationName, NameCounterpart, IsThrowing);
            }

            writer.WriteLine();
            WriteMethodHeader(writer, method, syntax, ImplementationName, NameCounterpart, IsThrowing);
        }
        else
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
        }

        methodParts.WriteBody(writer, method, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    private static void CheckMethod(IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.VirtualKeyword, SyntaxKind.OverrideKeyword, SyntaxKind.SealedKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.ExternKeyword, SyntaxKind.PartialKeyword], method);
        SupportRules.CheckAttributes(method, AttributeTarget.Other);

        CheckReturnTypeAttributes(method, syntax);

        if (syntax.ExplicitInterfaceSpecifier is not null)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (method.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of {method.ToDisplayString()} is not supported.", syntax.ReturnType.GetLocation());

        CheckMethodBody(method, syntax);
    }

    private static void CheckReturnTypeAttributes(IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        foreach (AttributeData Attribute in method.GetReturnTypeAttributes())
            if (Attribute.AttributeClass is not INamedTypeSymbol Class || !AttributeRules.IsIgnored(Class, AttributeTarget.Other))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAttribute, $"The attribute {Attribute.AttributeClass?.ToDisplayString()} is not supported.", Attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? syntax.GetLocation(), Attribute.AttributeClass);
    }

    private static void CheckMethodBody(IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        if (method.IsPartialDefinition || method.PartialImplementationPart is not null || method.PartialDefinitionPart is not null)
            throw UnsupportedException.Create(UnsupportedCode.PartialMethod, $"The partial method {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (!method.IsAbstract && syntax.Body is null && syntax.ExpressionBody is null)
            throw UnsupportedException.Create(UnsupportedCode.MethodWithoutBody, $"The method {method.ToDisplayString()} has no body.", syntax.Identifier.GetLocation());
    }

    // <<static>> function <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>, with the clauses of the method, reads * unless it is state-free, and its
    // expression as body.
    private void WritePureMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax, string name, Counterpart nameCounterpart)
    {
        BodyText.WriteStaticModifier(writer, method, nameCounterpart);
        writer.Write("function", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        methodParts.WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        parameterLists.WriteParameters(writer, method, syntax.ParameterList);
        writer.WriteText(": ", nameCounterpart);
        functions.WriteFunctionResultType(writer, method.ReturnType, Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), method, nameCounterpart);
        writer.WriteLine();
        contracts.WriteRequiresClauses(writer, method, isFunction: true);
        functions.WriteFunctionTail(writer, method, analysis.IsStateFreePureMethod(method), nameCounterpart);
        functions.WritePureMethodBody(writer, method, nameCounterpart);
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
        methodParts.WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        parameterLists.WriteParameters(writer, method, syntax.ParameterList);
        methodParts.WriteReturns(writer, TypeRules.GetResultType(method), DeclarationRules.GetReferenceParameters(method), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), isThrowing);
        writer.WriteLine();
        contracts.WriteFrameWithContracts(writer, method, nameCounterpart, isThrowing);
    }
}
