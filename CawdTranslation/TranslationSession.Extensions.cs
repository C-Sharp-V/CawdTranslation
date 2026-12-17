namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the members of extension blocks, each as its implementation method, a static method of the static class whose first parameter is the receiver
/// of an instance member, and their uses as calls of these methods (see the Extension Blocks section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The members of an extension block, in the order of declaration. The guard polyfills are not translated.
    private void WriteExtensionBlock(DafnyWriter writer, ExtensionBlockDeclarationSyntax block, ref bool isFirst)
    {
        SemanticModel Model = Sources.GetSemanticModel(block.SyntaxTree);

        foreach (MemberDeclarationSyntax Member in block.Members)
        {
            if (Member is MethodDeclarationSyntax Method && Model.GetDeclaredSymbol(Method) is IMethodSymbol MethodSymbol && !GuardRules.IsGuardPolyfill(MethodSymbol))
            {
                BodyText.WriteSeparator(writer, ref isFirst);
                _ = Recovery.Recover(() => WriteExtensionMethod(writer, MethodSymbol, Method));
            }
            else if (Member is PropertyDeclarationSyntax Property && Model.GetDeclaredSymbol(Property) is IPropertySymbol PropertySymbol)
            {
                BodyText.WriteSeparator(writer, ref isFirst);
                _ = Recovery.Recover(() => WriteExtensionProperty(writer, PropertySymbol, Property));
            }
        }
    }

    // static method <<#name>>(<<parameters>>) returns (<<results>>), named after the signature of the implementation method and with its parameters.
    private void WriteExtensionMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], method);
        SupportRules.CheckAttributes(method, AttributeTarget.Other);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(method);
        bool IsThrowing = Analysis.CanThrow(method);

        Names.WithExtensionImplementation(Implementation, () =>
        {
            // A pure method is a static function, whose expression is its body.
            if (Analysis.IsPureMethod(method))
            {
                WriteExtensionHeader(writer, method, Implementation, "function", NameCounterpart, isThrowing: false);
                WriteFunctionTail(writer, method, Analysis.IsStateFreePureMethod(method), NameCounterpart);
                WritePureMethodBody(writer, method, NameCounterpart);
                return;
            }

            WriteExtensionHeader(writer, method, Implementation, "method", NameCounterpart, IsThrowing);
            WriteBody(writer, method, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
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
            Names.WithExtensionImplementation(Implementation, () =>
            {
                if (Analysis.IsPureEligible(Getter))
                {
                    WriteExtensionHeader(writer, Getter, Implementation, "function", NameCounterpart, isThrowing: false);
                    WriteFunctionTail(writer, Getter, Analysis.IsStateFreeGetter(Getter), NameCounterpart);
                    WritePureGetterBody(writer, property, Getter, NameCounterpart);
                    return;
                }

                bool IsThrowing = Analysis.CanThrow(Getter);

                WriteExtensionHeader(writer, Getter, Implementation, "method", NameCounterpart, IsThrowing);
                WriteAccessorBody(writer, Getter, syntax, SyntaxKind.GetAccessorDeclaration, NameCounterpart, IsThrowing);
            });
        }

        if (property.SetMethod is IMethodSymbol Setter)
        {
            IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(Setter);
            bool IsThrowing = Analysis.CanThrow(Setter);

            BodyText.WriteSeparator(writer, ref IsFirst);
            Names.WithExtensionImplementation(Implementation, () =>
            {
                WriteExtensionHeader(writer, Setter, Implementation, "method", NameCounterpart, IsThrowing);
                WriteAccessorBody(writer, Setter, syntax, SyntaxKind.SetAccessorDeclaration, NameCounterpart, IsThrowing);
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
        writer.Write(Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(implementation), member.Name, NameLocation), nameCounterpart);

        if (!implementation.TypeParameters.IsEmpty)
        {
            writer.Write("<", nameCounterpart);

            for (int i = 0; i < implementation.TypeParameters.Length; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", nameCounterpart);

                TypeParameters.WriteTypeParameter(writer, implementation.TypeParameters[i], addedCounterpart: nameCounterpart);
            }

            writer.Write(">", nameCounterpart);
        }

        ParameterLists.WriteParameters(writer, implementation, syntax: null);

        // A function is a pure getter, whose reads clause the caller writes before its ensures clauses.
        if (kind == "function")
        {
            writer.WriteText(": ", nameCounterpart);
            WriteFunctionResultType(writer, implementation.ReturnType, nameCounterpart, NameLocation, member, nameCounterpart);
            writer.WriteLine();
            Contracts.WriteRequiresClauses(writer, member);
            return;
        }

        WriteReturns(writer, TypeRules.GetResultType(implementation), DeclarationRules.GetReferenceParameters(implementation), nameCounterpart, NameLocation, isThrowing);
        writer.WriteLine();
        Contracts.WriteFrameWithContracts(writer, member, nameCounterpart, isThrowing);
    }
}
