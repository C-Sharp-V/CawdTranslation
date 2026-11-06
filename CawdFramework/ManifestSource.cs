namespace CSharpV.Cawd.Framework;

using System.Collections.Immutable;
using System.Diagnostics;
using CSharpV.Cawd.Translation;

/// <summary>
/// Represents the content of the manifest source: the declared types, without their assembly, and the framework functions.
/// </summary>
/// <param name="Types">The declared types, whose <see cref="ManifestType.Assembly"/> is empty.</param>
/// <param name="Functions">The framework functions.</param>
[DebuggerDisplay("{Types.Length} types")]
internal record ManifestSource(ImmutableArray<ManifestType> Types, ImmutableArray<ManifestFunction> Functions);
