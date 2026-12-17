namespace CSharpV.Cawd.Framework;

using System.Collections.Immutable;
using System.Diagnostics;
using CSharpV.Cawd.Translation.Core;

/// <summary>
/// Represents the content of the manifest source: the external assemblies, the declared types, without their assembly, the framework functions, and the
/// types accepted as left to the contract catalog.
/// </summary>
/// <param name="ExternalAssemblies">The assemblies that are not in the reference pack and can contain declared types, with their supported versions.</param>
/// <param name="Types">The declared types, whose <see cref="ManifestType.Assembly"/> is empty.</param>
/// <param name="Functions">The framework functions.</param>
/// <param name="AcceptedTypes">The types accepted as left to the contract catalog.</param>
[DebuggerDisplay("{Types.Length} types")]
internal record ManifestSource(ImmutableArray<ManifestExternalAssembly> ExternalAssemblies,
                               ImmutableArray<ManifestType> Types,
                               ImmutableArray<ManifestFunction> Functions,
                               ImmutableArray<AcceptedType> AcceptedTypes);
