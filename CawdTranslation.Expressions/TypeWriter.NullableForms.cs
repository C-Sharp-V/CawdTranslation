namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <content>
/// Writes the nullable forms of type parameters (see the Nullable Type Parameters section of the specification).
/// </content>
internal sealed partial class TypeWriter
{
    // The method whose signature is being declared, as a member of the type that declares or inherits it, which gives the nullable forms of the type
    // parameters of its type, or null outside such a declaration.
    private IMethodSymbol? NullableFormContext;

    // During such a declaration, the type argument of each type parameter of the type of the definition of the method, whose signature is written instead,
    // so that T? remains the nullable form of T when T has a type argument that is not a type parameter.
    private Dictionary<ITypeParameterSymbol, ITypeSymbol>? NullableFormArgumentTable;

    /// <summary>
    /// Runs the declaration of the signature of a method. If the method has nullable forms of type parameters of its type, the signature is that of the
    /// definition of the method, where each T without annotation is written as its type argument in the given signature, and each T? as its nullable form,
    /// since the substitution of the type arguments would replace T? with the nullable type argument. Otherwise, the signature is the given one.
    /// </summary>
    /// <param name="signature">The method, as a member of the type that declares or inherits it.</param>
    /// <param name="declare">The declaration of the signature, given the method whose types it writes.</param>
    public void WithNullableFormContext(IMethodSymbol signature, Action<IMethodSymbol> declare)
    {
        if (!analysis.GetNullableForms(signature, Location.None).Any(p => !p.IsOfMethod))
        {
            declare(signature);
            return;
        }

        IMethodSymbol? PreviousContext = NullableFormContext;
        Dictionary<ITypeParameterSymbol, ITypeSymbol>? PreviousTable = NullableFormArgumentTable;
        List<ITypeParameterSymbol> ParameterList = TypeRules.GetAllTypeParameters(signature.OriginalDefinition.ContainingType);
        List<ITypeSymbol> ArgumentList = TypeRules.GetAllTypeArguments(signature.ContainingType);

        NullableFormContext = signature;
        NullableFormArgumentTable = new(SymbolEqualityComparer.Default);

        for (int i = 0; i < ParameterList.Count; i++)
            NullableFormArgumentTable[ParameterList[i]] = ArgumentList[i];

        try
        {
            declare(signature.OriginalDefinition);
        }
        finally
        {
            NullableFormContext = PreviousContext;
            NullableFormArgumentTable = PreviousTable;
        }
    }

    /// <summary>
    /// Writes the type arguments of the nullable forms of a called method, separated by commas, and preceded by a comma if the method has type arguments.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The called method.</param>
    /// <param name="formList">The nullable forms of the method.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is a type parameter, or is not supported.</exception>
    /// <exception cref="InvalidOperationException">The type of a type parameter is not found from the type of the method.</exception>
    /// <remarks>
    /// &lt;&lt;typeArgument&gt;&gt; for each nullable form of a called method, each preceded by , unless it is the first type argument: the type argument of the type
    /// parameter, of the call or of the receiver's type, with the ? annotation, or as it is for a value type. A type parameter has no nullable form.
    /// </remarks>
    public void WriteNullableTypeArguments(DafnyWriter writer, IMethodSymbol method, List<NullableForm> formList, Counterpart counterpart, Location location)
    {
        bool IsFirst = method.TypeArguments.IsEmpty;

        foreach (NullableForm Form in formList)
        {
            ITypeSymbol Argument = Form.IsOfMethod
                ? method.TypeArguments[Form.TypeParameter.Ordinal]
                : FindTypeArgument(method.ContainingType, Form.TypeParameter) ?? throw new InvalidOperationException($"The type of {Form.TypeParameter.ToDisplayString()} is not found from {method.ContainingType.ToDisplayString()}.");

            if (Argument is ITypeParameterSymbol)
                throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The type argument {Argument.ToDisplayString()} of {method.ToDisplayString()} is a type parameter, which has no nullable form.", location);

            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            WriteType(writer, Argument.IsValueType ? Argument : Argument.WithNullableAnnotation(NullableAnnotation.Annotated), counterpart, location);
        }
    }

    // During the declaration of a signature with nullable forms of type parameters of its type, a type parameter of the type of the definition is written as
    // its type argument, or as its nullable form with the ? annotation.
    private bool TryWriteSubstitutedTypeParameter(DafnyWriter writer, ITypeParameterSymbol type, Counterpart counterpart, Location location)
    {
        if (type.DeclaringMethod is not null || NullableFormArgumentTable is null || !NullableFormArgumentTable.TryGetValue(type.OriginalDefinition, out ITypeSymbol? Argument))
            return false;

        // In the declaration of the type itself, the type argument of T is T, which is written as a type parameter, not substituted again.
        if (type.NullableAnnotation != NullableAnnotation.Annotated && IsTypeParameter(Argument, type))
            writer.Write(names.GetTypeParameterName(type, location), counterpart);
        else if (type.NullableAnnotation != NullableAnnotation.Annotated)
            WriteType(writer, Argument, counterpart, location);
        else if (!TryWriteNullableForm(writer, type, counterpart, location))
            throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The nullable type parameter {type.ToDisplayString()} is not supported.", location);

        return true;
    }

    // T? is the nullable form of T: of the method that declares T, or, for a type parameter of a type, of the method whose signature is being declared, where
    // the nullable form of a type parameter of its root method corresponds to the type parameter of the type of the method that is its type argument.
    private bool TryWriteNullableForm(DafnyWriter writer, ITypeParameterSymbol type, Counterpart counterpart, Location location)
    {
        NullableForm? Form = type.DeclaringMethod is IMethodSymbol Method
            ? analysis.GetNullableForms(Method, location).FirstOrDefault(p => p.IsOfMethod && p.TypeParameter.Ordinal == type.Ordinal)
            : NullableFormContext is IMethodSymbol Context
                ? analysis.GetNullableForms(Context, location).FirstOrDefault(p => !p.IsOfMethod && IsTypeParameter(FindTypeArgument(Context.OriginalDefinition.ContainingType, p.TypeParameter), type))
                : null;

        if (Form is null)
            return false;

        writer.Write(Form.Name, counterpart);
        return true;
    }

    private static bool IsTypeParameter(ITypeSymbol? type, ITypeParameterSymbol typeParameter)
        => type is ITypeParameterSymbol TypeParameter && SymbolEqualityComparer.Default.Equals(TypeParameter.OriginalDefinition, typeParameter.OriginalDefinition);

    private static ITypeSymbol? FindTypeArgument(INamedTypeSymbol type, ITypeParameterSymbol typeParameter)
    {
        INamedTypeSymbol Declaring = typeParameter.ContainingType.OriginalDefinition;

        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.ContainingType)
        {
            IEnumerable<INamedTypeSymbol> Candidates = TypeRules.GetNetBases(Current).Prepend(Current);

            if (Candidates.FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.OriginalDefinition, Declaring)) is INamedTypeSymbol Constructed)
                return Constructed.TypeArguments[typeParameter.Ordinal];
        }

        return null;
    }
}
