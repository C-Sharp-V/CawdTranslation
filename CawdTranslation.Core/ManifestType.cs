namespace CSharpV.Cawd.Translation.Core;

using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents a type declared in the framework, in the framework manifest.
/// </summary>
/// <param name="Id">The documentation comment ID of the type.</param>
/// <param name="Assembly">The name of the reference assembly that contains the type, with which the contract catalog is queried for its methods.</param>
/// <param name="BaseClass">The base class that the framework declares for the type, as a type reference, or <see langword="null"/> if it declares none.</param>
/// <param name="Interfaces">The interfaces that the framework declares for the type, as type references.</param>
/// <param name="IsCollection">Whether the type is a collection, with an <c>Elements</c> function.</param>
/// <param name="ElementsReadsNoState">Whether the <c>Elements</c> function of the collection reads no mutable state.</param>
/// <param name="IsDerivable">Whether a class of the compilation can derive from the class.</param>
/// <param name="IsModeled">Whether the trait of the type is declared in a Dafny model.</param>
/// <param name="HasDefault">Whether a readonly structure declared in the framework has a default value: the constructor of its datatype without fields.</param>
[DebuggerDisplay("{Id,nq}")]
internal record ManifestType(string Id,
                             string Assembly,
                             string? BaseClass,
                             ImmutableArray<string> Interfaces,
                             bool IsCollection,
                             bool ElementsReadsNoState,
                             bool IsDerivable,
                             bool IsModeled,
                             bool HasDefault);
