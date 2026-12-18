namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates <see langword="typeof"/> expressions.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
internal sealed class TypeOfWriter(FrameworkDescription framework, ExternalTypes externals, TypeWriter types, ErrorRecovery recovery, DependencyTracker dependencies)
{
    /// <summary>
    /// Writes a <see langword="typeof"/> expression: <c>TypeOf&lt;&lt;&lt;type&gt;&gt;&gt;()</c> for a type whose translation no other C# type shares, and <c>TypeOfId("&lt;&lt;id&gt;&gt;")</c> for a closed type that has no translation or that shares it.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="typeOf">The expression.</param>
    /// <exception cref="UnsupportedException">The type has a type parameter, and its translation is shared or not supported.</exception>
    /// <remarks>
    /// TypeOf&lt;&lt;&lt;type&gt;&gt;&gt;() for a type whose translation no other C# type shares, so that typeof(T) and typeof of its type argument give the same object, and
    /// TypeOfId("&lt;&lt;id&gt;&gt;") for a closed type that has no translation or that shares it, such as nint with long.
    /// </remarks>
    public void WriteTypeOf(DafnyWriter writer, ITypeOfOperation typeOf)
    {
        Counterpart TypeOfCounterpart = Counterpart.Of(typeOf.Syntax);
        Location TypeOfLocation = typeOf.Syntax.GetLocation();
        ITypeSymbol Operand = typeOf.TypeOperand.IsReferenceType ? typeOf.TypeOperand.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : typeOf.TypeOperand;

        if (typeOf.Type is not INamedTypeSymbol TypeType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {typeOf.Syntax} is not supported.", TypeOfLocation);

        if (!framework.TryGetType(TypeType, out _))
            throw externals.CreateUnresolvedTypeException(TypeType, TypeOfLocation);

        if (!HasSharedTranslation(Operand) && CanWriteType(Operand, TypeOfLocation))
        {
            writer.WriteText("TypeOf<", TypeOfCounterpart);
            types.WriteType(writer, Operand, TypeOfCounterpart, TypeOfLocation);
            writer.WriteText(">()", TypeOfCounterpart);
            return;
        }

        if (IsOpenType(Operand))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {typeOf.Syntax} applies to a type that has a type parameter, and whose translation is shared with another type or is not supported.", TypeOfLocation);

        writer.WriteText("TypeOfId(", TypeOfCounterpart);
        writer.Write($"\"{GetTypeOfId(typeOf.TypeOperand)}\"", TypeOfCounterpart);
        writer.Write(")", TypeOfCounterpart);
    }

    // nint and nuint are translated as long and ulong, or as int and uint, depending on the options.
    private static bool HasSharedTranslation(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr || GetComponentTypes(type).Any(HasSharedTranslation);

    // Whether a type is translated as a type that has a translation of its own, and whose dependencies are resolved.
    private bool CanWriteType(ITypeSymbol type, Location location)
    {
        List<INamedTypeSymbol> DependencyList = [];

        try
        {
            dependencies.RunDeferred(DependencyList, () => recovery.RunTentatively(() => types.WriteType(new DafnyWriter(), type, Counterpart.Approximate, location)));
            return DependencyList.All(externals.IsResolvedType);
        }
        catch (UnsupportedException)
        {
            return false;
        }
    }

    private static bool IsOpenType(ITypeSymbol type)
        => type is ITypeParameterSymbol || GetComponentTypes(type).Any(IsOpenType);

    // The reference ID of an unbound generic type names its type parameters, as My.Shape{T}, which is also the ID of a closed type with a type argument named T.
    // The ID of its definition, My.Shape`1, is used instead.
    private static string GetTypeOfId(ITypeSymbol type)
        => type is INamedTypeSymbol { IsUnboundGenericType: true } Unbound
            ? Identifiers.GetTypeId(Unbound)[2..]
            : DocumentationCommentId.CreateReferenceId(type);

    // The element type of an array, or the type arguments of a named type, including those of its containing types.
    private static List<ITypeSymbol> GetComponentTypes(ITypeSymbol type)
        => type switch
        {
            IArrayTypeSymbol Array => [Array.ElementType],
            INamedTypeSymbol Named => TypeRules.GetAllTypeArguments(Named),
            _ => [],
        };
}
