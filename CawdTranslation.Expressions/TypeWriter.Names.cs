namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <content>
/// Gets the names of the types that are not declared in C# code: integer types, floating-point types and external value types.
/// </content>
internal sealed partial class TypeWriter
{
    private const string NullableName = "Nullable";

    /// <summary>
    /// Gets the Dafny name of an integer type or <see langword="char"/>, such as <c>int32</c>, used in the names of the functions of the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    /// <exception cref="InvalidOperationException">The type has no such name.</exception>
    /// <remarks>
    /// The Dafny name of an integer type or char, such as int32, used in the names of the functions of the framework.
    /// </remarks>
    public string GetNumericName(ITypeSymbol type)
        => TryGetSpecialTypeName(type, Location.None, out string? Name) ? Name : throw new InvalidOperationException($"The type {type.ToDisplayString()} is not an integer type.");

    /// <summary>
    /// Gets whether two types have the same Dafny type: they are the same type, or integer types or <see langword="char"/> translated to the same name, such as <see langword="int"/> and <see langword="nint"/>.
    /// </summary>
    /// <param name="source">The first type.</param>
    /// <param name="destination">The second type.</param>
    /// <returns><see langword="true"/> if the types have the same Dafny type; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">A type is not supported.</exception>
    /// <remarks>
    /// Two types have the same Dafny type if they are the same type, or integer types or char translated to the same name, such as int and nint.
    /// </remarks>
    public bool HasSameDafnyType(ITypeSymbol source, ITypeSymbol destination)
        => source.Equals(destination, SymbolEqualityComparer.Default) ||
           (TryGetSpecialTypeName(source, Location.None, out string? SourceName) && TryGetSpecialTypeName(destination, Location.None, out string? DestinationName) && SourceName == DestinationName);

    /// <summary>
    /// Gets the Dafny name of a type that has one of its own, such as an integer type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location for errors.</param>
    /// <param name="name">The name, if the type has one.</param>
    /// <returns><see langword="true"/> if the type has a name; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public bool TryGetSpecialTypeName(ITypeSymbol type, Location location, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? name)
    {
        if (type.SpecialType is SpecialType.System_Single or SpecialType.System_Double)
        {
            name = type.SpecialType == SpecialType.System_Single ? "float32" : "float64";
            return true;
        }

        if (type.SpecialType == SpecialType.System_Decimal)
            throw UnsupportedException.Create(UnsupportedCode.DecimalType, "The type decimal is not supported.", location, type);

        if (type.SpecialType == SpecialType.System_Object)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, "The type object is not supported.", location, type);

        // nint and nuint have the size given by the options.
        name = type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr
            ? $"{(type.SpecialType == SpecialType.System_UIntPtr ? "u" : string.Empty)}int{(options.NativeIntegerSize == NativeIntegerSize.Bits32 ? "32" : "64")}"
            : TypeRules.SpecialTypeNameTable.GetValueOrDefault(type.SpecialType);

        return name is not null;
    }

    /// <summary>
    /// Gets the Dafny name of an external value type, <c>rational</c> or <c>integer</c>, once the version of its assembly is checked.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The framework doesn't declare the types of this version of the assembly.</exception>
    /// <remarks>
    /// rational or integer, once the version of the assembly of the type is checked.
    /// </remarks>
    public string GetExternalValueTypeName(INamedTypeSymbol type, Location location)
    {
        CheckExternalAssemblyVersion(type.ContainingAssembly, location);
        return TypeRules.ExternalValueTypeNameTable[Identifiers.GetTypeId(type)];
    }

    // The declarations of the framework are valid only for the versions of an external assembly that the manifest lists.
    private void CheckExternalAssemblyVersion(IAssemblySymbol assembly, Location location)
    {
        Version ReferencedVersion = assembly.Identity.Version;

        if (!framework.TryGetExternalAssemblyVersions(assembly.Name, out ImmutableArray<Version> VersionList))
            throw UnsupportedException.Create(UnsupportedCode.ExternalAssemblyVersion, $"The assembly {assembly.Name} is not an external assembly of the CAWD framework.", location);

        if (!VersionList.Contains(ReferencedVersion))
        {
            string ListedVersions = string.Join(", ", VersionList.Select(p => p.ToString()));

            throw UnsupportedException.Create(UnsupportedCode.ExternalAssemblyVersion, $"Version {ReferencedVersion} of the assembly {assembly.Name} is referenced, but the CAWD framework declares its types for version {ListedVersions} only.", location);
        }
    }

    // rational or integer, or Nullable<rational> or Nullable<integer> for a type that can be null.
    private void WriteExternalValueType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        string Name = GetExternalValueTypeName(type, location);

        if (TypeRules.CanBeNull(type))
        {
            writer.Write(NullableName, counterpart);
            writer.Write("<", counterpart);
            writer.Write(Name, counterpart);
            writer.Write(">", counterpart);
        }
        else
        {
            writer.Write(Name, counterpart);
        }
    }
}
