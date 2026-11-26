namespace CSharpV.Cawd.Framework;

using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents the inputs of a build of the framework.
/// </summary>
/// <param name="ManifestSource">The text of the manifest source.</param>
/// <param name="Models">The Dafny models.</param>
/// <param name="ReferenceDirectory">The directory of the reference assemblies.</param>
/// <param name="ReferencePackVersion">The version of the reference pack.</param>
/// <param name="ExternalAssemblyPaths">The paths of the external assemblies, which are not in the reference pack and contain declared types.</param>
/// <param name="CatalogVersion">The version of the contract catalog package.</param>
/// <param name="DafnyCommand">The command that runs Dafny.</param>
/// <param name="OutputDirectory">The directory where the library and the manifest are copied.</param>
[DebuggerDisplay("{OutputDirectory,nq}")]
internal record BuilderInputs(string ManifestSource,
                              ImmutableArray<DafnyModel> Models,
                              string ReferenceDirectory,
                              string ReferencePackVersion,
                              ImmutableArray<string> ExternalAssemblyPaths,
                              string CatalogVersion,
                              string DafnyCommand,
                              string OutputDirectory);
