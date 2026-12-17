namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents the nullable form of a type parameter, a type parameter of the declaration of a method without source that stands for <c>T?</c> (see the
/// Nullable Type Parameters section of the specification).
/// </summary>
/// <param name="TypeParameter">The type parameter whose nullable form this is: for a type parameter of the method, the type parameter of the method with the
/// same position as in its root method; for a type parameter of a type, the type parameter of the type of the root method, or of a type that contains it.</param>
/// <param name="Name">The Dafny name of the nullable form.</param>
[DebuggerDisplay("{Name,nq}")]
internal record NullableForm(ITypeParameterSymbol TypeParameter, string Name)
{
    /// <summary>
    /// Gets a value indicating whether the type parameter is a type parameter of the method, rather than of a type.
    /// </summary>
    public bool IsOfMethod => TypeParameter.DeclaringMethod is not null;
}
