namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Checks that declarations and uses of them are supported by the translation.
/// </summary>
internal static class SupportRules
{
    /// <summary>
    /// Checks the attributes of a symbol: each must be ignored on its target (see the Attributes section).
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <param name="target">What the attributes apply to.</param>
    /// <exception cref="UnsupportedException">An attribute is not ignored on the target.</exception>
    public static void CheckAttributes(ISymbol symbol, AttributeTarget target)
    {
        foreach (AttributeData Attribute in symbol.GetAttributes())
            if (Attribute.AttributeClass is not INamedTypeSymbol Class || !AttributeRules.IsIgnored(Class, target))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAttribute, $"The attribute {Attribute.AttributeClass?.ToDisplayString()} is not supported.", Attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? DeclarationRules.GetLocation(symbol), Attribute.AttributeClass);
    }

    /// <summary>
    /// Checks the modifiers of a type.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="supportedKinds">The kinds of modifiers supported, in addition to those that are ignored.</param>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">A modifier is not supported.</exception>
    public static void CheckModifiers(SyntaxTokenList modifiers, ImmutableArray<SyntaxKind> supportedKinds, INamedTypeSymbol type)
    {
        foreach (SyntaxToken Modifier in modifiers)
        {
            bool IsIgnored = Modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or
                                                SyntaxKind.InternalKeyword or SyntaxKind.FileKeyword or SyntaxKind.PartialKeyword;

            if (!IsIgnored && !supportedKinds.Contains(Modifier.Kind()))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedModifier, $"The modifier {Modifier.ValueText} of {type.ToDisplayString()} is not supported.", Modifier.GetLocation());
        }
    }

    /// <summary>
    /// Checks the modifiers of a member.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="supportedKinds">The kinds of modifiers supported, in addition to those that are ignored.</param>
    /// <param name="member">The member.</param>
    /// <exception cref="UnsupportedException">A modifier is not supported.</exception>
    public static void CheckMemberModifiers(SyntaxTokenList modifiers, SyntaxKind[] supportedKinds, ISymbol member)
    {
        foreach (SyntaxToken Modifier in modifiers)
        {
            bool IsIgnored = Modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword;

            // Asynchronous code is translated as synchronous code, and async is ignored where it is supported.
            if (Modifier.IsKind(SyntaxKind.AsyncKeyword))
            {
                TaskRules.CheckAsyncModifier(Modifier, member);
                continue;
            }

            if (!IsIgnored && !supportedKinds.Contains(Modifier.Kind()))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedModifier, $"The modifier {Modifier.ValueText} of {member.ToDisplayString()} is not supported.", Modifier.GetLocation());
        }
    }

    /// <summary>
    /// Checks that a type is not a union.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The type is a union.</exception>
    public static void CheckUnion(INamedTypeSymbol type, Location location)
    {
        if (type.IsUnion)
            throw UnsupportedException.Create(UnsupportedCode.UnionType, $"The union {type.ToDisplayString()} is not supported.", location);
    }

    /// <summary>
    /// Creates the exception reported for a symbol of a kind that is not supported.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException UnsupportedKind(ISymbol symbol)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The symbol {symbol.ToDisplayString()} is not a class, a record, an interface, an enum, a readonly structure or a delegate type.", DeclarationRules.GetLocation(symbol));

    /// <summary>
    /// Checks that a record is supported.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The record is abstract, derives from another record, or declares its own copy constructor or operators.</exception>
    /// <remarks>
    /// A record must not derive from a record, be abstract, nor declare its copy constructor or its equality operators.
    /// </remarks>
    public static void CheckRecord(INamedTypeSymbol type, Location location)
    {
        if (type.BaseType is INamedTypeSymbol { IsRecord: true })
            throw UnsupportedException.Create(UnsupportedCode.RecordInheritance, $"The record {type.ToDisplayString()} derives from the record {type.BaseType.ToDisplayString()}.", location);

        if (type.IsAbstract)
            throw UnsupportedException.Create(UnsupportedCode.AbstractRecord, $"The record {type.ToDisplayString()} is abstract.", location);

        foreach (IMethodSymbol Method in type.GetMembers().OfType<IMethodSymbol>().Where(p => !p.IsImplicitlyDeclared))
        {
            bool IsCopyConstructor = Method.MethodKind == MethodKind.Constructor && Method.Parameters.Length == 1 && Method.Parameters[0].Type.Equals(type, SymbolEqualityComparer.Default);

            if (IsCopyConstructor || Method.MethodKind == MethodKind.UserDefinedOperator)
                throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The record {type.ToDisplayString()} declares its own {(IsCopyConstructor ? "copy constructor" : "equality operators")}.", DeclarationRules.GetLocation(Method));
        }
    }

    /// <summary>
    /// Checks the receiver and the members of an extension block.
    /// </summary>
    /// <param name="extension">The extension block.</param>
    /// <exception cref="UnsupportedException">The receiver has a modifier, or a member is not supported.</exception>
    /// <remarks>
    /// An extension block must have a receiver without modifier, and members that are methods or properties. Its guard polyfills are accepted and not translated.
    /// </remarks>
    public static void CheckExtensionBlock(INamedTypeSymbol extension)
    {
        Location BlockLocation = DeclarationRules.GetLocation(extension);

        if (extension.ExtensionParameter is IParameterSymbol { RefKind: not RefKind.None } or IParameterSymbol { ScopedKind: not ScopedKind.None })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The receiver of the extension block for {extension.ExtensionParameter.Type.ToDisplayString()} has a modifier.", BlockLocation);

        if (extension.ExtensionParameter is IParameterSymbol Receiver)
            CheckAttributes(Receiver, AttributeTarget.Parameter);

        foreach (ISymbol Member in extension.GetMembers().Where(p => !p.IsImplicitlyDeclared))
            CheckExtensionMember(Member);
    }

    private static void CheckExtensionMember(ISymbol member)
    {
        if (member is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The extension operator {member.Name} is not supported.", DeclarationRules.GetLocation(member));

        if (member is not (IMethodSymbol or IPropertySymbol))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExtensionMember, $"The extension member {member.Name} is not a method or a property.", DeclarationRules.GetLocation(member));
    }

    /// <summary>
    /// Checks that a generated member is supported in a type written by hand.
    /// </summary>
    /// <param name="type">The type that contains the member.</param>
    /// <param name="member">The member.</param>
    /// <exception cref="UnsupportedException">The member is a field, an event, a constructor or an operator.</exception>
    /// <remarks>
    /// A generated field, constructor, operator, conversion or event of a type written by hand is not supported. Its generated methods and properties are
    /// declared without body, and not checked.
    /// </remarks>
    public static void CheckGeneratedMember(INamedTypeSymbol type, ISymbol member)
    {
        string? Kind = member switch
        {
            IFieldSymbol => "field",
            IEventSymbol => "event",
            IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "constructor",
            IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "operator",
            _ => null,
        };

        if (Kind is not null)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The generated {Kind} {member.ToDisplayString()} of {type.ToDisplayString()} is not supported in a type written by hand.", DeclarationRules.GetLocation(member), member);
    }

    /// <summary>
    /// Checks a parameter of a lambda.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <exception cref="UnsupportedException">The parameter has an attribute that is not supported, a modifier or a default value, or is a discard.</exception>
    public static void CheckLambdaParameter(IParameterSymbol parameter)
    {
        CheckAttributes(parameter, AttributeTarget.Parameter);

        if (parameter.RefKind != RefKind.None || parameter.ScopedKind != ScopedKind.None || parameter.IsParams || parameter.HasExplicitDefaultValue || parameter.IsDiscard)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The parameter {parameter.Name} of a lambda has a modifier or a default value, or is a discard.", DeclarationRules.GetLocation(parameter));
    }

    /// <summary>
    /// Checks that a method called on a value of a type parameter is declared by one of its bounds.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The method is not declared by one of the bounds.</exception>
    /// <remarks>
    /// A method called on a value of a type parameter through a type that is not one of its bounds, such as a method of object, has no declaration that the
    /// translated code can call.
    /// </remarks>
    public static void CheckTypeParameterReceiver(IInvocationOperation invocation)
    {
        if (invocation.Instance?.Type is ITypeParameterSymbol TypeParameter && !TypeParameter.ConstraintTypes.Any(p => p.OriginalDefinition.Equals(invocation.TargetMethod.ContainingType.OriginalDefinition, SymbolEqualityComparer.Default)))
            throw UnsupportedException.Create(UnsupportedCode.TypeParameterReceiver, $"The method {invocation.TargetMethod.ToDisplayString()} is called on a value of the type parameter {TypeParameter.Name}, through a type that is not one of its bounds.", invocation.Syntax.GetLocation());
    }

    /// <summary>
    /// Checks that <see langword="string"/> is not the argument of a type parameter that has the <see langword="class"/> constraint.
    /// </summary>
    /// <param name="typeParameters">The type parameters.</param>
    /// <param name="typeArguments">The type arguments.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    /// <remarks>
    /// string is not supported as the type argument of a type parameter with the class constraint, through which the code could compare strings by reference.
    /// </remarks>
    public static void CheckStringTypeArguments(ImmutableArray<ITypeParameterSymbol> typeParameters, ImmutableArray<ITypeSymbol> typeArguments, Location location)
    {
        for (int i = 0; i < typeParameters.Length && i < typeArguments.Length; i++)
            if (typeArguments[i].SpecialType == SpecialType.System_String && typeParameters[i].HasReferenceTypeConstraint)
                throw UnsupportedException.Create(UnsupportedCode.StringConversion, $"The type argument string of the type parameter {typeParameters[i].Name} has the class constraint.", location);
    }
}
