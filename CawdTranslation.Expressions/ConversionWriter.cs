namespace CSharpV.Cawd.Translation.Expressions;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes the conversions between Dafny types, and checks the conversions that Dafny doesn't have (see the Expressions section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
internal sealed class ConversionWriter(FrameworkDescription framework, DafnyNames names, InvariantConditions invariants, TypeWriter types, DependencyTracker dependencies)
{
    /// <summary>
    /// Writes the name of the trait of a class, or of an interface, with its type arguments and without <c>?</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class or the interface.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteNonNullTypeName(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        dependencies.RequireType(type);
        writer.Write(names.GetTypeName(type, type.TypeKind == TypeKind.Interface ? IdentifierKind.Interface : IdentifierKind.Trait, location), counterpart);
        types.WriteTypeArguments(writer, type, counterpart, location);
    }

    /// <summary>
    /// Writes a value converted to a class or an interface, <c>&lt;&lt;value&gt;&gt; as &lt;&lt;trait&gt;&gt;</c>, followed by the conversion to the subset type of a class with invariants.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The class or the interface.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteConvertedValue(DafnyWriter writer, DafnyWriter value, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        void WriteAs(DafnyWriter p)
        {
            p.Append(value);
            p.WriteText(" as ", counterpart);
            WriteNonNullTypeName(p, type, counterpart, location);
        }

        if (invariants.HasInvariants(type))
            WriteInvariantConversion(writer, type, counterpart, WriteAs);
        else
            WriteAs(writer);
    }

    /// <summary>
    /// Writes the conversion of a value of the trait or the datatype of a type with invariants, <c>l_&lt;&lt;#name&gt;&gt;&lt;&lt;typeArguments&gt;&gt;(&lt;&lt;value&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type with invariants.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="writeValue">Writes the value.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteInvariantConversion(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Action<DafnyWriter> writeValue)
    {
        Location TypeLocation = DeclarationRules.GetLocation(type);

        dependencies.RequireType(type);
        writer.Write(names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation), counterpart);
        types.WriteTypeArguments(writer, type, counterpart, TypeLocation);
        writer.Write("(", counterpart);
        writeValue(writer);
        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the conversion of a number, <c>(&lt;&lt;expression&gt;&gt; as &lt;&lt;type&gt;&gt;)</c>, or the number alone if both types have the same Dafny type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">Writes the number.</param>
    /// <param name="source">The type of the number.</param>
    /// <param name="destination">The type to which it is converted.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">A type is not supported.</exception>
    public void WriteNumericConversion(DafnyWriter writer, Action<DafnyWriter> value, ITypeSymbol source, ITypeSymbol destination, Counterpart counterpart)
    {
        Location NoLocation = Location.None;

        if (types.TryGetSpecialTypeName(source, NoLocation, out string? SourceName) && types.TryGetSpecialTypeName(destination, NoLocation, out string? DestinationName) && SourceName == DestinationName)
        {
            value(writer);
            return;
        }

        writer.Write("(", counterpart);
        value(writer);
        writer.WriteText(" as ", counterpart);
        types.WriteType(writer, destination, counterpart, NoLocation);
        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Checks that a value of a type converts to a base class or an interface of that type in Dafny.
    /// </summary>
    /// <param name="baseType">The base class or the interface.</param>
    /// <param name="type">The type of the value.</param>
    /// <param name="subject">What relies on the conversion, which starts the message.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type is declared in the framework, and doesn't follow its base.</exception>
    /// <remarks>
    /// A value of a type converts to a base class or an interface of that type in Dafny only if the type follows it: a type declared in the framework only
    /// extends the bases that the manifest declares for it, directly or through the declared types (see the Expressions section of the specification).
    /// </remarks>
    public void CheckFollowedBase(ITypeSymbol baseType, ITypeSymbol type, string subject, Location location)
    {
        if (baseType is not INamedTypeSymbol Base ||
            type is not INamedTypeSymbol Derived ||
            SymbolEqualityComparer.Default.Equals(Base.OriginalDefinition, Derived.OriginalDefinition) ||
            !TypeRules.IsSameOrBase(Base, Derived) ||
            framework.IsFollowed(Derived, Base))
        {
            return;
        }

        string DerivedName = Derived.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();
        string BaseName = Base.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();

        throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"{subject} relies on the conversion of {DerivedName} to {BaseName}, which {DerivedName} doesn't derive from in the CAWD framework.", location);
    }

    /// <summary>
    /// Gets the text of the translation of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns>The text.</returns>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public string GetDafnyTypeText(ITypeSymbol type, Location location)
    {
        DafnyWriter Writer = new();

        types.WriteType(Writer, type, Counterpart.Approximate, location);
        return Writer.Text;
    }

    /// <summary>
    /// Gets whether two types are different Dafny types because of the nullable annotations of their type arguments or elements.
    /// </summary>
    /// <param name="source">The first type.</param>
    /// <param name="destination">The second type.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns><see langword="true"/> if the types are different Dafny types; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">A type is not supported.</exception>
    /// <remarks>
    /// Dafny type parameters are invariant: types that differ in the nullable annotations of their type arguments or elements, at any depth, are different Dafny
    /// types. The annotation of the type itself, such as string and string?, gives a subset type, to which a value converts.
    /// </remarks>
    public bool HasDifferentNestedAnnotations(ITypeSymbol source, ITypeSymbol destination, Location location)
        => !source.Equals(destination, SymbolEqualityComparer.IncludeNullability) &&
           GetDafnyTypeText(source.WithNullableAnnotation(NullableAnnotation.NotAnnotated), location) != GetDafnyTypeText(destination.WithNullableAnnotation(NullableAnnotation.NotAnnotated), location);
}
