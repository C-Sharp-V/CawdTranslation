namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <summary>
/// Translates the nullable forms of the type parameters that the declaration of a method without source uses with the <c>?</c> annotation, and their type
/// arguments in calls (see the Nullable Type Parameters section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    // The type parameters of a method that have a nullable form: those that the signature of its root method uses with the ? annotation, if the root method
    // has no source, in their order. A method with source that has such a root method would need the nullable forms in its body, which is not supported.
    private List<ITypeParameterSymbol> GetNullableForms(IMethodSymbol method, Location location)
    {
        IMethodSymbol Root = GetRootMethod(method.OriginalDefinition);

        if (Root.TypeParameters.IsEmpty || !Root.DeclaringSyntaxReferences.IsEmpty)
            return [];

        HashSet<int> OrdinalSet = [];

        foreach (ITypeSymbol Type in Root.Parameters.Select(p => p.Type).Append(Root.ReturnType))
            AddNullableTypeParameters(OrdinalSet, Type, Root);

        return OrdinalSet.Count > 0 && !method.OriginalDefinition.DeclaringSyntaxReferences.IsEmpty
            ? throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The method {method.ToDisplayString()} overrides or implements {Root.ToDisplayString()}, whose signature uses a nullable type parameter.", location)
            : [.. method.OriginalDefinition.TypeParameters.Where(p => OrdinalSet.Contains(p.Ordinal))];
    }

    // The ordinals of the type parameters of a method that a type uses with the ? annotation, at any depth.
    private static void AddNullableTypeParameters(HashSet<int> ordinalSet, ITypeSymbol type, IMethodSymbol method)
    {
        switch (type)
        {
            case ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated } TypeParameter when SymbolEqualityComparer.Default.Equals(TypeParameter.DeclaringMethod?.OriginalDefinition, method):
                _ = ordinalSet.Add(TypeParameter.Ordinal);
                break;
            case IArrayTypeSymbol Array:
                AddNullableTypeParameters(ordinalSet, Array.ElementType, method);
                break;
            case INamedTypeSymbol Named:
                foreach (ITypeSymbol Argument in Named.TypeArguments)
                    AddNullableTypeParameters(ordinalSet, Argument, method);

                break;
            default:
                break;
        }
    }

    // The name of the nullable form of a type parameter: the hash of the identifier of the type parameter followed by ?, with the g_ prefix.
    private string GetNullableFormName(ITypeParameterSymbol typeParameter, Location location)
    {
        ITypeParameterSymbol Named = ToImplementationTypeParameter(typeParameter);

        return Identifiers.TryGetTypeParameterId(Named, framework, out string Id, out Unsupported Feature)
            ? GetName(IdentifierKind.TypeParameter, $"{Id}?", $"{Named.Name}?", location)
            : throw new UnsupportedException(Feature);
    }

    // T? is the nullable form of T if T is a type parameter of a method that has one for it.
    private bool TryWriteNullableForm(DafnyWriter writer, ITypeParameterSymbol type, Counterpart counterpart, Location location)
    {
        if (type.DeclaringMethod is not IMethodSymbol Method || !GetNullableForms(Method, location).Any(p => p.Ordinal == type.Ordinal))
            return false;

        writer.Write(GetNullableFormName(type, location), counterpart);
        return true;
    }

    // , <<#nullableForm>> for each nullable form of the type parameters of a method declaration.
    private void WriteNullableForms(DafnyWriter writer, IMethodSymbol method, Counterpart counterpart)
    {
        foreach (ITypeParameterSymbol TypeParameter in GetNullableForms(method, GetLocation(method)))
        {
            writer.Write(",", counterpart);
            writer.WriteSpace();
            writer.Write(GetNullableFormName(TypeParameter, GetLocation(TypeParameter)), counterpart);
        }
    }

    // , <<typeArgument>> for each nullable form of the type parameters of a called method: the type argument of the type parameter with the ? annotation,
    // or as it is for a value type. A type parameter has no nullable form.
    private void WriteNullableTypeArguments(DafnyWriter writer, IMethodSymbol method, Counterpart counterpart, Location location)
    {
        foreach (ITypeParameterSymbol TypeParameter in GetNullableForms(method, location))
        {
            ITypeSymbol Argument = method.TypeArguments[TypeParameter.Ordinal];

            if (Argument is ITypeParameterSymbol)
                throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The type argument {Argument.ToDisplayString()} of {method.ToDisplayString()} is a type parameter, which has no nullable form.", location);

            writer.WriteText(", ", counterpart);
            WriteType(writer, Argument.IsValueType ? Argument : Argument.WithNullableAnnotation(NullableAnnotation.Annotated), counterpart, location);
        }
    }
}
