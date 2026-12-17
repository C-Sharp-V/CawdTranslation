namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the <c>typeof</c> expressions (see the typeof Expressions section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // TypeOf<<<type>>>() for a type whose translation no other C# type shares, so that typeof(T) and typeof of its type argument give the same object, and
    // TypeOfId("<<id>>") for a closed type that has no translation or that shares it, such as nint with long.
    private void WriteTypeOf(DafnyWriter writer, ITypeOfOperation typeOf)
    {
        Counterpart TypeOfCounterpart = Counterpart.Of(typeOf.Syntax);
        Location TypeOfLocation = typeOf.Syntax.GetLocation();
        ITypeSymbol Operand = typeOf.TypeOperand.IsReferenceType ? typeOf.TypeOperand.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : typeOf.TypeOperand;

        if (typeOf.Type is not INamedTypeSymbol TypeType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {typeOf.Syntax} is not supported.", TypeOfLocation);

        if (!Framework.TryGetType(TypeType, out _))
            throw Externals.CreateUnresolvedTypeException(TypeType, TypeOfLocation);

        if (!HasSharedTranslation(Operand) && CanWriteType(Operand, TypeOfLocation))
        {
            writer.WriteText("TypeOf<", TypeOfCounterpart);
            WriteType(writer, Operand, TypeOfCounterpart, TypeOfLocation);
            writer.WriteText(">()", TypeOfCounterpart);
            return;
        }

        if (IsOpenType(Operand))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {typeOf.Syntax} applies to a type that has a type parameter, and whose translation is shared with another type or is not supported.", TypeOfLocation);

        writer.WriteText("TypeOfId(", TypeOfCounterpart);
        writer.Write($"\"{GetTypeOfId(typeOf.TypeOperand)}\"", TypeOfCounterpart);
        writer.Write(")", TypeOfCounterpart);
    }

    // The reference ID of an unbound generic type names its type parameters, as My.Shape{T}, which is also the ID of a closed type with a type argument named T.
    // The ID of its definition, My.Shape`1, is used instead.
    private static string GetTypeOfId(ITypeSymbol type)
        => type is INamedTypeSymbol { IsUnboundGenericType: true } Unbound
            ? Identifiers.GetTypeId(Unbound)[2..]
            : DocumentationCommentId.CreateReferenceId(type);

    // Whether a type is translated as a type that has a translation of its own, and whose dependencies are resolved.
    private bool CanWriteType(ITypeSymbol type, Location location)
    {
        List<INamedTypeSymbol>? PreviousList = DeferredDependencyList;
        List<INamedTypeSymbol> DependencyList = [];

        DeferredDependencyList = DependencyList;

        try
        {
            Recovery.RunTentatively(() => WriteType(new DafnyWriter(), type, Counterpart.Approximate, location));
            return DependencyList.All(Externals.IsResolvedType);
        }
        catch (UnsupportedException)
        {
            return false;
        }
        finally
        {
            DeferredDependencyList = PreviousList;
        }
    }

    // nint and nuint are translated as long and ulong, or as int and uint, depending on the options.
    private static bool HasSharedTranslation(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr || GetComponentTypes(type).Any(HasSharedTranslation);

    private static bool IsOpenType(ITypeSymbol type)
        => type is ITypeParameterSymbol || GetComponentTypes(type).Any(IsOpenType);

    // The element type of an array, or the type arguments of a named type, including those of its containing types.
    private static List<ITypeSymbol> GetComponentTypes(ITypeSymbol type)
        => type switch
        {
            IArrayTypeSymbol Array => [Array.ElementType],
            INamedTypeSymbol Named => TypeRules.GetAllTypeArguments(Named),
            _ => [],
        };
}
