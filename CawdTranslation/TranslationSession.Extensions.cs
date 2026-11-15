namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the members of extension blocks, each as its implementation method, a static method of the static class whose first parameter is the receiver
/// of an instance member, and their uses as calls of these methods (see the Extension Blocks section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    // The receivers of extension property targets, given as the first argument of the calls of their accessors.
    private readonly Dictionary<DafnyWriter, DafnyWriter> ExtensionReceiverTable = [];

    // The implementation method of the extension member being written, whose first parameter is the receiver of the block.
    private IMethodSymbol? CurrentExtensionImplementation;

    private static bool IsExtensionMember(ISymbol member)
        => member.ContainingType is { IsExtension: true };

    private static IMethodSymbol GetExtensionImplementation(IMethodSymbol member)
        => member.OriginalDefinition.AssociatedExtensionImplementation ?? throw new InvalidOperationException($"The extension member {member.Name} has no implementation method.");

    // The receiver of an extension block is represented by the first parameter of the implementation method of the member being written.
    private IParameterSymbol GetImplementationReceiver(IParameterSymbol receiver)
        => CurrentExtensionImplementation is IMethodSymbol { Parameters.IsEmpty: false } Implementation ? Implementation.Parameters[0] : receiver;

    // The type parameters of an extension block, and those of its members, are the type parameters of the implementation methods, those of the block first.
    // The type parameters of the block are those of the implementation method of the member being written.
    private ITypeParameterSymbol ToImplementationTypeParameter(ITypeParameterSymbol typeParameter)
        => TypeParameterSubstitutionTable.TryGetValue(typeParameter, out ITypeParameterSymbol? Substitute) ? Substitute
            : typeParameter.ContainingSymbol is INamedTypeSymbol { IsExtension: true } && CurrentExtensionImplementation is IMethodSymbol Current
            ? Current.TypeParameters[typeParameter.Ordinal]
            : typeParameter.DeclaringMethod is IMethodSymbol { ContainingType: { IsExtension: true } Block } Member && Member.OriginalDefinition.AssociatedExtensionImplementation is IMethodSymbol Implementation
                ? Implementation.TypeParameters[Block.TypeParameters.Length + typeParameter.Ordinal]
                : typeParameter;

    // An extension block must have a receiver without modifier, and members that are methods or properties. Its guard polyfills are accepted and not translated.
    private static void CheckExtensionBlock(INamedTypeSymbol extension)
    {
        Location BlockLocation = GetLocation(extension);

        if (extension.ExtensionParameter is IParameterSymbol { RefKind: not RefKind.None } or IParameterSymbol { ScopedKind: not ScopedKind.None })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The receiver of the extension block for {extension.ExtensionParameter.Type.ToDisplayString()} has a modifier.", BlockLocation);

        if (extension.ExtensionParameter is IParameterSymbol Receiver)
            CheckAttributes(Receiver, AttributeTarget.Parameter);

        foreach (ISymbol Member in extension.GetMembers().Where(p => !p.IsImplicitlyDeclared))
        {
            Location MemberLocation = GetLocation(Member);

            if (Member is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion })
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The extension operator {Member.Name} is not supported.", MemberLocation);

            if (Member is not (IMethodSymbol or IPropertySymbol))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The extension member {Member.Name} is not a method or a property.", MemberLocation);
        }
    }

    // The members of an extension block, in the order of declaration. The guard polyfills are not translated.
    private void WriteExtensionBlock(DafnyWriter writer, ExtensionBlockDeclarationSyntax block, ref bool isFirst)
    {
        SemanticModel Model = GetSemanticModel(block.SyntaxTree);

        foreach (MemberDeclarationSyntax Member in block.Members)
        {
            if (Member is MethodDeclarationSyntax Method && Model.GetDeclaredSymbol(Method) is IMethodSymbol MethodSymbol && !IsGuardPolyfill(MethodSymbol))
            {
                WriteSeparator(writer, ref isFirst);
                _ = Recover(() => WriteExtensionMethod(writer, MethodSymbol, Method));
            }
            else if (Member is PropertyDeclarationSyntax Property && Model.GetDeclaredSymbol(Property) is IPropertySymbol PropertySymbol)
            {
                WriteSeparator(writer, ref isFirst);
                _ = Recover(() => WriteExtensionProperty(writer, PropertySymbol, Property));
            }
        }
    }

    // static method <<#name>>(<<parameters>>) returns (<<results>>), named after the signature of the implementation method and with its parameters.
    private void WriteExtensionMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], method);
        CheckAttributes(method, AttributeTarget.Other);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        IMethodSymbol Implementation = GetExtensionImplementation(method);
        bool IsThrowing = CanThrow(method);

        WithExtensionImplementation(Implementation, () =>
        {
            // A pure method is a static function, whose expression is its body.
            if (IsPureMethod(method))
            {
                WriteExtensionHeader(writer, method, Implementation, "function", NameCounterpart, isThrowing: false);
                WriteFunctionTail(writer, method, IsStateFreePureMethod(method), NameCounterpart);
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
        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], property);
        CheckAttributes(property, AttributeTarget.Other);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        bool IsFirst = true;

        if (property.GetMethod is IMethodSymbol Getter)
        {
            IMethodSymbol Implementation = GetExtensionImplementation(Getter);

            IsFirst = false;
            WithExtensionImplementation(Implementation, () =>
            {
                if (IsPureEligible(Getter))
                {
                    WriteExtensionHeader(writer, Getter, Implementation, "function", NameCounterpart, isThrowing: false);
                    WriteFunctionTail(writer, Getter, IsStateFreeGetter(Getter), NameCounterpart);
                    WritePureGetterBody(writer, property, Getter, NameCounterpart);
                    return;
                }

                bool IsThrowing = CanThrow(Getter);

                WriteExtensionHeader(writer, Getter, Implementation, "method", NameCounterpart, IsThrowing);
                WriteAccessorBody(writer, Getter, syntax, SyntaxKind.GetAccessorDeclaration, NameCounterpart, IsThrowing);
            });
        }

        if (property.SetMethod is IMethodSymbol Setter)
        {
            IMethodSymbol Implementation = GetExtensionImplementation(Setter);
            bool IsThrowing = CanThrow(Setter);

            WriteSeparator(writer, ref IsFirst);
            WithExtensionImplementation(Implementation, () =>
            {
                WriteExtensionHeader(writer, Setter, Implementation, "method", NameCounterpart, IsThrowing);
                WriteAccessorBody(writer, Setter, syntax, SyntaxKind.SetAccessorDeclaration, NameCounterpart, IsThrowing);
            });
        }
    }

    private void WithExtensionImplementation(IMethodSymbol implementation, Action write)
    {
        IMethodSymbol? Previous = CurrentExtensionImplementation;
        CurrentExtensionImplementation = implementation;

        try
        {
            write();
        }
        finally
        {
            CurrentExtensionImplementation = Previous;
        }
    }

    // static method <<#name>>(<<parameters>>) returns (<<results>>), followed by the frame clause, or static function <<#name>>(<<parameters>>): <<type>>.
    private void WriteExtensionHeader(DafnyWriter writer, IMethodSymbol member, IMethodSymbol implementation, string kind, Counterpart nameCounterpart, bool isThrowing)
    {
        Location NameLocation = GetLocation(member);

        writer.Write("static", nameCounterpart);
        writer.WriteSpace();
        writer.Write(kind, nameCounterpart);
        writer.WriteSpace();
        writer.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(implementation), member.Name, NameLocation), nameCounterpart);

        if (!implementation.TypeParameters.IsEmpty)
        {
            writer.Write("<", nameCounterpart);

            for (int i = 0; i < implementation.TypeParameters.Length; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", nameCounterpart);

                WriteTypeParameter(writer, implementation.TypeParameters[i], addedCounterpart: nameCounterpart);
            }

            writer.Write(">", nameCounterpart);
        }

        WriteParameters(writer, implementation, syntax: null);

        // A function is a pure getter, whose reads clause the caller writes before its ensures clauses.
        if (kind == "function")
        {
            writer.WriteText(": ", nameCounterpart);
            WriteFunctionResultType(writer, implementation.ReturnType, nameCounterpart, NameLocation, member, nameCounterpart);
            writer.WriteLine();
            WriteRequiresClauses(writer, member);
            return;
        }

        WriteReturns(writer, GetResultType(implementation), GetReferenceParameters(implementation), nameCounterpart, NameLocation, isThrowing);
        writer.WriteLine();
        WriteFrameWithContracts(writer, member, nameCounterpart, isThrowing);
    }

    // A call of an extension method: <<#class>>.<<#name>>(<<receiver>>, <<arguments>>), with the implementation method, and the receiver as the first argument of
    // an instance member.
    private void WriteExtensionCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        Location CallLocation = invocation.Syntax.GetLocation();
        List<IArgumentOperation> ReferenceArguments = [.. invocation.Arguments.Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out })];

        if (ReferenceArguments.Count > 0)
            CheckReferenceArguments(ReferenceArguments);

        DafnyWriter Call = new();

        WriteExtensionAccessorName(Call, invocation.TargetMethod, GetCallNameCounterpart(invocation.Syntax), CallLocation);
        WriteArguments(Call, invocation.Arguments, GetCallNameCounterpart(invocation.Syntax), leadingValue: invocation.Instance);

        if (IsPureMethod(invocation.TargetMethod))
        {
            WriteRead(writer, invocation, p => p.Append(Call));
            return;
        }

        if (ReferenceArguments.Count > 0)
            WriteReferenceCallResult(writer, invocation, invocation.TargetMethod.OriginalDefinition, Call, ReferenceArguments);
        else
            WriteMethodCallResult(writer, invocation, invocation.TargetMethod.OriginalDefinition, Call);
    }

    // <<#class>>.<<#name>><<typeArguments>>, with the name of the implementation method of an extension member, and the type arguments of the block followed by
    // those of the member.
    private void WriteExtensionAccessorName(DafnyWriter writer, IMethodSymbol member, Counterpart counterpart, Location location)
    {
        IMethodSymbol Implementation = GetExtensionImplementation(member);
        List<ITypeSymbol> TypeArgumentList = [.. member.ContainingType.TypeArguments, .. member.TypeArguments];

        CheckStringTypeArguments(member.ContainingType.TypeParameters, member.ContainingType.TypeArguments, location);
        CheckStringTypeArguments(member.TypeParameters, member.TypeArguments, location);

        WriteStaticPrefix(writer, Implementation.ContainingType, counterpart, location);
        writer.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(Implementation), member.Name, location), counterpart);

        if (TypeArgumentList.Count == 0)
            return;

        writer.Write("<", counterpart);

        for (int i = 0; i < TypeArgumentList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            WriteType(writer, TypeArgumentList[i], counterpart, location);
        }

        writer.Write(">", counterpart);
    }

    // A read of an extension property: a call of the implementation function of a pure getter, translated in place, or of its implementation method.
    private void WriteExtensionPropertyRead(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        IMethodSymbol Getter = property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no get accessor.");
        Counterpart NameCounterpart = GetCallNameCounterpart(property.Syntax);
        Location ReadLocation = property.Syntax.GetLocation();
        DafnyWriter Call = new();

        WriteExtensionAccessorName(Call, Getter, NameCounterpart, ReadLocation);
        WriteArguments(Call, [], NameCounterpart, leadingValue: property.Instance);

        if (IsPureGetterRead(Getter))
            WriteRead(writer, property, p => p.Append(Call));
        else
            WriteMethodCallResult(writer, property, Getter.OriginalDefinition, Call);
    }

    // The prefix of an extension property target: <<#class>>., with the receiver, evaluated into a temporary variable if needed, given to the accessors.
    private DafnyWriter TranslateExtensionPropertyPrefix(BodyContext context, IPropertyReferenceOperation property)
    {
        Counterpart NameCounterpart = GetCallNameCounterpart(property.Syntax);
        Location TargetLocation = property.Syntax.GetLocation();
        IMethodSymbol Accessor = property.Property.SetMethod ?? property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no accessor.");
        DafnyWriter Prefix = new();

        WriteStaticPrefix(Prefix, GetExtensionImplementation(Accessor).ContainingType, NameCounterpart, TargetLocation);

        if (property.Instance is IOperation Instance)
        {
            DafnyWriter Receiver = Instance is IParameterReferenceOperation or ILocalReferenceOperation
                ? TranslateValue(context, Instance)
                : WriteValueTemporary(context, TranslateValue(context, Instance, isDirect: true), GetDeclaredType(Instance), Counterpart.Of(Instance.Syntax), TargetLocation);

            ExtensionReceiverTable[Prefix] = Receiver;
        }

        return Prefix;
    }
}
