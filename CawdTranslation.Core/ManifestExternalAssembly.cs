namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents an external assembly in the framework manifest: an assembly that is not in the reference pack, and that contains declared types.
/// </summary>
/// <param name="Name">The name of the assembly.</param>
/// <param name="Versions">The versions of the assembly that the declarations of its types are valid for.</param>
[DebuggerDisplay("{Name,nq}")]
internal record ManifestExternalAssembly(string Name, ImmutableArray<Version> Versions);
