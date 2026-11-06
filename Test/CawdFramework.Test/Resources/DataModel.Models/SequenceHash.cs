namespace CSharpV.Models;

using System;
using System.Collections.Immutable;

/// <summary>
/// Computes hash codes of collections that are consistent with <c>SequenceEqual</c>.
/// </summary>
internal static class SequenceHash
{
    /// <summary>
    /// Gets a hash code that combines the hash code of each item of a collection, in order.
    /// </summary>
    /// <typeparam name="T">The type of items.</typeparam>
    /// <param name="items">The collection.</param>
    /// <precondition condition="!items.IsDefault" cref="ArgumentException"><paramref name="items"/> is the default value of <see cref="ImmutableArray{T}"/>.</precondition>
    public static int Combine<T>(ImmutableArray<T> items)
    {
        // The records of the data model never hold a default array, so this check only states the precondition.
        if (items.IsDefault)
            throw new ArgumentException("The collection is the default value.", nameof(items));

        int Hash = 0;

        foreach (T Item in items)
            Hash = HashCode.Combine(Hash, Item);

        return Hash;
    }
}
