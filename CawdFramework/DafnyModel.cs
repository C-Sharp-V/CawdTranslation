namespace CSharpV.Cawd.Framework;

using System.Diagnostics;

/// <summary>
/// Represents a Dafny model: a file written by hand that declares what the builder cannot generate.
/// </summary>
/// <param name="Path">The path of its resource, such as <c>System.Runtime/String.dfy</c>, with forward slashes.</param>
/// <param name="Content">The Dafny text.</param>
[DebuggerDisplay("{Path,nq}")]
internal record DafnyModel(string Path, string Content);
