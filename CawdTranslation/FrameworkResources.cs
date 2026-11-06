namespace CSharpV.Cawd.Translation;

using System;
using System.IO;

/// <summary>
/// Gives access to the files of the CAWD framework embedded in the translation library.
/// </summary>
internal static class FrameworkResources
{
    /// <summary>
    /// The name of the resource that holds the Dafny library of the framework.
    /// </summary>
    public const string LibraryName = "CawdFramework.doo";

    /// <summary>
    /// The name of the resource that holds the framework manifest.
    /// </summary>
    public const string ManifestName = "CawdFramework.json";

    /// <summary>
    /// The message of the exception thrown when the framework is missing.
    /// </summary>
    public const string MissingFrameworkMessage = "The CAWD framework is missing: run the framework builder, then build the translation library again.";

    /// <summary>
    /// Opens a new read-only stream on an embedded file of the framework, positioned at the beginning.
    /// </summary>
    /// <param name="name">The name of the resource.</param>
    /// <returns>The stream, which the caller disposes of.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing, as in a build made before the first run of the framework builder.</exception>
    public static Stream Open(string name)
        => typeof(FrameworkResources).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(MissingFrameworkMessage);
}
