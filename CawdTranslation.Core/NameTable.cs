namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;

/// <summary>
/// Computes the hashed Dafny names of the identifiers of a translation, and records them in the table of identifiers.
/// </summary>
internal sealed class NameTable : IDisposable
{
    private const int HashLength = 8;

    private readonly SHA256 Algorithm = SHA256.Create();
    private readonly Dictionary<string, CSharpIdentifier> Table = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the prefix of the names of a kind.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <returns>The prefix, such as <c>m_</c>.</returns>
    public static string GetPrefix(IdentifierKind kind)
        => kind switch
        {
            IdentifierKind.Class => "c_",
            IdentifierKind.Interface => "i_",
            IdentifierKind.Method => "m_",
            IdentifierKind.ImplementationMethod => "b_",
            IdentifierKind.Field => "f_",
            IdentifierKind.ConstructorBody => "k_",
            IdentifierKind.Constructor => "n_",
            IdentifierKind.Parameter => "p_",
            IdentifierKind.Variable => "v_",
            IdentifierKind.TypeParameter => "g_",
            IdentifierKind.Trait => "t_",
            IdentifierKind.StaticStateTrait => "z_",
            IdentifierKind.StaticStateFunction => "s_",
            IdentifierKind.StaticInitializer => "a_",
            IdentifierKind.IncomingValue => "o_",
            IdentifierKind.Enum => "u_",
            IdentifierKind.Datatype => "x_",
            IdentifierKind.DatatypeConstructor => "y_",
            IdentifierKind.InvariantSubset => "e_",
            IdentifierKind.NullableInvariantSubset => "d_",
            IdentifierKind.InvariantConversion => "l_",
            IdentifierKind.Closure => "r_",
            IdentifierKind.InvariantAxiom => "j_",
            IdentifierKind.UncheckedInstances => "q_",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a kind of name."),
        };

    /// <summary>
    /// Gets whether the names of a kind are stored in the table of identifiers. The names of traits and of the declarations of the static state are internal values, which are not stored.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <returns><see langword="true"/> if the names are stored; otherwise, <see langword="false"/>.</returns>
    public static bool IsStored(IdentifierKind kind)
        => kind is not (IdentifierKind.Trait or IdentifierKind.StaticStateTrait or IdentifierKind.StaticStateFunction or IdentifierKind.StaticInitializer);

    /// <summary>
    /// Computes the name of an identifier: the prefix of its kind, followed by the first 16 lowercase hexadecimal characters of the SHA256 hash of the UTF-8 encoding of its fully prefixed form.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <param name="fullIdentifier">The fully prefixed form of the identifier.</param>
    /// <returns>The name, such as <c>v_5d57c7d78a5c8281</c>.</returns>
    public string GetName(IdentifierKind kind, string fullIdentifier)
    {
        byte[] Hash = Algorithm.ComputeHash(Encoding.UTF8.GetBytes(fullIdentifier));
        StringBuilder Builder = new(GetPrefix(kind), (HashLength * 2) + 2);

        for (int i = 0; i < HashLength; i++)
            _ = Builder.Append(Hash[i].ToString("x2", CultureInfo.InvariantCulture));

        return Builder.ToString();
    }

    /// <summary>
    /// Computes the name of an identifier, and records it in the table of identifiers if names of its kind are stored.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <param name="fullIdentifier">The fully prefixed form of the identifier.</param>
    /// <param name="source">The C# identifier, such as the name of a variable or the bare name of a method.</param>
    /// <param name="location">The location of the identifier, used if its name collides with that of another identifier.</param>
    /// <param name="name">The name, if there is no collision.</param>
    /// <param name="unsupported">The collision, if the table already has the name for another identifier.</param>
    /// <returns><see langword="true"/> if there is no collision; otherwise, <see langword="false"/>.</returns>
    public bool TryAdd(IdentifierKind kind, string fullIdentifier, string source, Location location, out string name, out Unsupported unsupported)
    {
        name = GetName(kind, fullIdentifier);
        unsupported = Unsupported.Empty;

        if (!IsStored(kind))
            return true;

        if (!Table.TryGetValue(name, out CSharpIdentifier? Existing))
        {
            Table.Add(name, new CSharpIdentifier { Source = source, FullIdentifier = fullIdentifier });
            return true;
        }

        if (Existing.FullIdentifier == fullIdentifier)
            return true;

        unsupported = Unsupported.Create(UnsupportedCode.HashCollision, $"The identifiers {Existing.FullIdentifier} and {fullIdentifier} have the same name {name}.", location);
        return false;
    }

    /// <summary>
    /// Gets the content of the table of identifiers.
    /// </summary>
    /// <returns>The table, whose keys are the names and whose values are the identifiers they come from.</returns>
    public ImmutableDictionary<string, CSharpIdentifier> ToImmutable()
        => Table.ToImmutableDictionary(StringComparer.Ordinal);

    /// <inheritdoc/>
    public void Dispose()
        => Algorithm.Dispose();
}
