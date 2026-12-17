namespace CSharpV.Cawd.Translation.Core;

using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents the content of the framework manifest, <c>CawdFramework.json</c>.
/// </summary>
/// <param name="CatalogVersion">The version of the contract catalog package used to build the framework.</param>
/// <param name="ReferencePackVersion">The version of the reference pack whose assemblies were used to build the framework.</param>
/// <param name="RuntimeAssemblies">The names of the assemblies of the reference pack.</param>
/// <param name="ExternalAssemblies">The assemblies that are not in the reference pack and contain declared types, with the versions that the declarations are valid for.</param>
/// <param name="Assemblies">The assemblies that contain a declared type, with their contract version.</param>
/// <param name="Types">The declared types.</param>
/// <param name="Functions">The framework functions.</param>
/// <param name="MemberClauses">The <c>requires</c> and <c>ensures</c> clauses of the methods and functions without body of the Dafny models of the derivable classes.</param>
/// <param name="ExcludedMethods">The documentation comment IDs of the public methods, constructors and accessors of the declared types that the framework doesn't declare.</param>
[DebuggerDisplay("{CatalogVersion,nq} {ReferencePackVersion,nq}")]
internal record FrameworkManifest(string CatalogVersion,
                                  string ReferencePackVersion,
                                  ImmutableArray<string> RuntimeAssemblies,
                                  ImmutableArray<ManifestExternalAssembly> ExternalAssemblies,
                                  ImmutableArray<ManifestAssembly> Assemblies,
                                  ImmutableArray<ManifestType> Types,
                                  ImmutableArray<ManifestFunction> Functions,
                                  ImmutableArray<ManifestMemberClauses> MemberClauses,
                                  ImmutableArray<string> ExcludedMethods);
