namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Decides which types have a default value, and writes it.
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
internal sealed class DefaultValues(FrameworkDescription framework, ExternalTypes externals, ExcludedCode excluded, DafnyNames names, TypeWriter types, DependencyTracker dependencies)
{
    /// <summary>
    /// Gets whether a type has a default value: the value of a field before any initializer or constructor runs.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type has a default value; otherwise, <see langword="false"/>.</returns>
    public bool HasDefault(ITypeSymbol type)
        => TypeRules.IsIntegerType(type) || TypeRules.IsFloatType(type) || TypeRules.IsDecimalType(type) || type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char || type.TypeKind == TypeKind.Enum ||
           type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
           (type is INamedTypeSymbol { IsTupleType: true } Tuple && Tuple.TupleElements.All(p => HasDefault(p.Type))) ||
           (type.IsReferenceType && type.TypeKind != TypeKind.Delegate && type is not ITypeParameterSymbol && TypeRules.CanBeNull(type)) ||
           (type is INamedTypeSymbol Structure && HasStructureDefault(Structure));

    /// <summary>
    /// Writes the default value of a type that has one.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">A type argument of a structure is not supported.</exception>
    public void WriteDefault(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart)
        => WriteDefault(writer, type, counterpart, nullLocation: null);

    // With a location, the null value of a nullable value type is written with its type: Dafny cannot infer it in a comparison of tuples, such as from
    // (NoValue, 0).0.HasValue?.
    private void WriteDefault(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location? nullLocation)
    {
        if (type is INamedTypeSymbol Structure && HasStructureDefault(Structure))
        {
            WriteStructureDefault(writer, Structure, counterpart);
        }
        else if (GetSimpleDefault(type) is string SimpleDefault)
        {
            writer.WriteText(SimpleDefault, counterpart);
        }
        else if (nullLocation is not null && TypeRules.IsNullableValueType(type))
        {
            types.WriteType(writer, type, counterpart, nullLocation);
            writer.WriteText(".NoValue", counterpart);
        }
        else if (TypeRules.IsNullableValueType(type) || TypeRules.IsExternalValueType(type))
        {
            writer.Write("NoValue", counterpart);
        }
        else if (type is INamedTypeSymbol { IsTupleType: true } Tuple)
        {
            WriteTupleDefault(writer, Tuple, counterpart, nullLocation);
        }
        else
        {
            writer.Write("null", counterpart);
        }
    }

    // The default value of a numeric type, char, an enum or bool, or null for another type.
    private static string? GetSimpleDefault(ITypeSymbol type)
        => TypeRules.IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || type.TypeKind == TypeKind.Enum ? "0" :
           TypeRules.IsFloatType(type) ? ValueText.FormatFloat(0, TypeRules.GetFloatSize(type)) :
           TypeRules.IsDecimalType(type) ? ValueText.FormatDecimal(0) :
           type.SpecialType == SpecialType.System_Boolean ? "false" :
           null;

    private void WriteTupleDefault(DafnyWriter writer, INamedTypeSymbol tuple, Counterpart counterpart, Location? nullLocation)
    {
        writer.Write("(", counterpart);

        for (int i = 0; i < tuple.TupleElements.Length; i++)
        {
            if (i > 0)
            {
                writer.Write(",", counterpart);
                writer.WriteSpace();
            }

            WriteDefault(writer, tuple.TupleElements[i].Type, counterpart, nullLocation);
        }

        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the default value of a readonly structure that has one.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The structure.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">A type argument of the structure is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;#constructorName&gt;&gt;(&lt;&lt;default1&gt;&gt;, ..., &lt;&lt;defaultN&gt;&gt;), with the default values of the fields, or &lt;&lt;#structure&gt;&gt;&lt;&lt;typeArguments&gt;&gt;.&lt;&lt;#constructorName&gt;&gt; for a
    /// structure without source, or generated or unverified, whose datatype has a constructor without fields.
    /// </remarks>
    public void WriteStructureDefault(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
    {
        dependencies.RequireType(type);

        if (type.DeclaringSyntaxReferences.IsEmpty || excluded.IsExcludedType(type))
        {
            writer.Write(names.GetTypeName(type, IdentifierKind.Datatype, Location.None), counterpart);
            types.WriteTypeArguments(writer, type, counterpart, Location.None);
            writer.Write(".", counterpart);
            writer.Write(names.GetTypeName(type, IdentifierKind.DatatypeConstructor, Location.None), counterpart);
            return;
        }

        writer.Write(names.GetTypeName(type, IdentifierKind.DatatypeConstructor, DeclarationRules.GetLocation(type)), counterpart);
        writer.Write("(", counterpart);

        ImmutableArray<InstanceField> FieldList = [.. DeclarationRules.GetInstanceFields(type.OriginalDefinition)];

        for (int i = 0; i < FieldList.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            WriteDefault(writer, FieldList[i].Type, counterpart);
        }

        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the default value of a type, written <see langword="default"/> or <c>default(T)</c>, as for a field without initializer.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="operation">The expression.</param>
    /// <exception cref="UnsupportedException">The type has no default value.</exception>
    public void WriteDefaultValue(DafnyWriter writer, ITypeSymbol? type, IOperation operation)
    {
        if (type is null || !HasDefault(type))
            throw UnsupportedException.Create(UnsupportedCode.StructureWithoutDefault, $"The type {type?.ToDisplayString()} of {operation.Syntax} has no default value.", operation.Syntax.GetLocation());

        WriteDefault(writer, type, Counterpart.Of(operation.Syntax), OperationRules.IsInTupleComparison(operation) ? operation.Syntax.GetLocation() : null);
    }

    private bool HasStructureDefault(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Struct && type.IsReadOnly &&
           (type.DeclaringSyntaxReferences.IsEmpty
               ? framework.TryGetType(type.OriginalDefinition, out ManifestType? DeclaredType) ? DeclaredType.HasDefault : externals.IsExternalType(type.OriginalDefinition)
               : excluded.IsExcludedType(type) || DeclarationRules.GetInstanceFields(type.OriginalDefinition).All(p => HasDefault(p.Type)));
}
