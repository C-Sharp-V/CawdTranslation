namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Diagnostics;

/// <summary>
/// Represents an assembly that contains a type declared in the framework, in the framework manifest.
/// </summary>
/// <param name="Name">The name of the assembly.</param>
/// <param name="ContractVersion">The version of the contracts used for the methods of the assembly, or <see langword="null"/> if the assembly has no contracts.</param>
[DebuggerDisplay("{Name,nq} {ContractVersion}")]
internal record ManifestAssembly(string Name, Version? ContractVersion);
