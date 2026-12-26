namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the members of extension blocks to static members (see the Extension Members section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="members">Resolves the members that translated code uses.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="functions">Translates the parts of the functions of pure getters and pure methods.</param>
/// <param name="properties">Translates properties to functions and methods.</param>
/// <param name="generatedDeclarations">Generates the declarations, without body, of the members whose code is not translated.</param>
internal sealed class ExtensionWriter(SourceCompilations sources, ExcludedCode excluded, MemberResolver members, DafnyNames names, MethodAnalysis analysis, ErrorRecovery recovery, TypeParameterWriter typeParameters, ContractWriter contracts, ParameterWriter parameterLists, MethodPartWriter methodParts, FunctionWriter functions, PropertyWriter properties, GeneratedDeclarationWriter generatedDeclarations)
{
    /// <summary>
    /// Writes the members of an extension block, in the order of declaration.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="block">The extension block.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    /// <remarks>
    /// The members of an extension block, in the order of declaration. The guard polyfills are not translated, and a generated or unverified member is
    /// declared without body.
    /// </remarks>
    public void WriteExtensionBlock(DafnyWriter writer, ExtensionBlockDeclarationSyntax block, ref bool isFirst)
    {
        SemanticModel Model = sources.GetSemanticModel(block.SyntaxTree);

        foreach (MemberDeclarationSyntax Member in block.Members)
        {
            if (Member is MethodDeclarationSyntax Method && Model.GetDeclaredSymbol(Method) is IMethodSymbol MethodSymbol && !GuardRules.IsGuardPolyfill(MethodSymbol))
            {
                if (excluded.IsExcludedMember(MethodSymbol))
                {
                    WriteExcludedMethods(writer, [MethodSymbol], ref isFirst);
                    continue;
                }

                BodyText.WriteSeparator(writer, ref isFirst);
                _ = recovery.Recover(() => WriteExtensionMethod(writer, MethodSymbol, Method));
            }
            else if (Member is PropertyDeclarationSyntax Property && Model.GetDeclaredSymbol(Property) is IPropertySymbol PropertySymbol)
            {
                if (excluded.IsExcludedMember(PropertySymbol))
                {
                    WriteExcludedMethods(writer, [PropertySymbol.GetMethod, PropertySymbol.SetMethod], ref isFirst);
                    continue;
                }

                BodyText.WriteSeparator(writer, ref isFirst);
                _ = recovery.Recover(() => WriteExtensionProperty(writer, PropertySymbol, Property));
            }
        }
    }

    // The declarations of a generated or unverified method, or of the accessors of a property. A member whose declaration cannot be generated is not declared.
    private void WriteExcludedMethods(DafnyWriter writer, IEnumerable<IMethodSymbol?> methods, ref bool isFirst)
    {
        foreach (IMethodSymbol Method in methods.OfType<IMethodSymbol>().Where(members.IsDeclaredGeneratedMember))
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            generatedDeclarations.WriteGeneratedMethod(writer, Method, Method, isRedeclaration: false);
        }
    }

    // static method <<#name>>(<<parameters>>) returns (<<results>>), named after the signature of the implementation method and with its parameters.
    private void WriteExtensionMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], method);
        SupportRules.CheckAttributes(method, AttributeTarget.Other);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(method);
        bool IsThrowing = analysis.CanThrow(method);

        names.WithExtensionImplementation(Implementation, () =>
        {
            // A pure method is a static function, whose expression is its body.
            if (analysis.IsPureMethod(method))
            {
                WriteExtensionHeader(writer, method, Implementation, "function", NameCounterpart, isThrowing: false);
                functions.WriteFunctionTail(writer, method, analysis.IsStateFreePureMethod(method), NameCounterpart);
                functions.WritePureMethodBody(writer, method, NameCounterpart);
                return;
            }

            WriteExtensionHeader(writer, method, Implementation, "method", NameCounterpart, IsThrowing);
            methodParts.WriteBody(writer, method, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
        });
    }

    // The accessors of an extension property: a static function for a pure getter, and static methods otherwise.
    private void WriteExtensionProperty(DafnyWriter writer, IPropertySymbol property, PropertyDeclarationSyntax syntax)
    {
        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], property);
        SupportRules.CheckAttributes(property, AttributeTarget.Other);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(Getter);

            IsFirst = false;
            names.WithExtensionImplementation(Implementation, () =>
            {
                if (analysis.IsPureEligible(Getter))
                {
                    WriteExtensionHeader(writer, Getter, Implementation, "function", NameCounterpart, isThrowing: false);
                    functions.WriteFunctionTail(writer, Getter, analysis.IsStateFreeGetter(Getter), NameCounterpart);
                    functions.WritePureGetterBody(writer, property, Getter, NameCounterpart);
                    return;
                }

                bool IsThrowing = analysis.CanThrow(Getter);

                WriteExtensionHeader(writer, Getter, Implementation, "method", NameCounterpart, IsThrowing);
                properties.WriteAccessorBody(writer, Getter, syntax, SyntaxKind.GetAccessorDeclaration, NameCounterpart, IsThrowing);
            });
        }

        if (property.SetMethod is IMethodSymbol Setter)
        {
            IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(Setter);
            bool IsThrowing = analysis.CanThrow(Setter);

            BodyText.WriteSeparator(writer, ref IsFirst);
            names.WithExtensionImplementation(Implementation, () =>
            {
                WriteExtensionHeader(writer, Setter, Implementation, "method", NameCounterpart, IsThrowing);
                properties.WriteAccessorBody(writer, Setter, syntax, SyntaxKind.SetAccessorDeclaration, NameCounterpart, IsThrowing);
            });
        }
    }

    // static method <<#name>>(<<parameters>>) returns (<<results>>), followed by the frame clause, or static function <<#name>>(<<parameters>>): <<type>>.
    private void WriteExtensionHeader(DafnyWriter writer, IMethodSymbol member, IMethodSymbol implementation, string kind, Counterpart nameCounterpart, bool isThrowing)
    {
        Location NameLocation = DeclarationRules.GetLocation(member);

        writer.Write("static", nameCounterpart);
        writer.WriteSpace();
        writer.Write(kind, nameCounterpart);
        writer.WriteSpace();
        writer.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(implementation), member.Name, NameLocation), nameCounterpart);

        if (!implementation.TypeParameters.IsEmpty)
        {
            writer.Write("<", nameCounterpart);

            for (int i = 0; i < implementation.TypeParameters.Length; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", nameCounterpart);

                typeParameters.WriteTypeParameter(writer, implementation.TypeParameters[i], addedCounterpart: nameCounterpart);
            }

            writer.Write(">", nameCounterpart);
        }

        parameterLists.WriteParameters(writer, implementation, syntax: null);

        // A function is a pure getter, whose reads clause the caller writes before its ensures clauses.
        if (kind == "function")
        {
            writer.WriteText(": ", nameCounterpart);
            functions.WriteFunctionResultType(writer, implementation.ReturnType, nameCounterpart, NameLocation, member, nameCounterpart);
            writer.WriteLine();
            contracts.WriteRequiresClauses(writer, member, isFunction: true);
            return;
        }

        methodParts.WriteReturns(writer, TypeRules.GetResultType(implementation), DeclarationRules.GetReferenceParameters(implementation), nameCounterpart, NameLocation, isThrowing);
        writer.WriteLine();
        contracts.WriteFrameWithContracts(writer, member, nameCounterpart, isThrowing);
    }
}
