namespace CSharpV.Cawd.Translation;

using System;
using System.IO;
using System.Reflection;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Contracts.Catalog;

/// <summary>
/// Creates instances of <see cref="Translator"/>.
/// </summary>
public static class TranslatorFactory
{
    /// <summary>
    /// Gets the version of the contract catalog package that the translation library uses, without its build metadata.
    /// </summary>
    internal static string LoadedCatalogVersion { get; } = GetPackageVersion(typeof(ContractCatalog).Assembly);

    /// <summary>
    /// Creates a translator.
    /// </summary>
    /// <param name="options">The options of the translation.</param>
    /// <returns>The translator.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The framework is missing from the translation library, or it was built with another version of the contract catalog than the one loaded.</exception>
    /// <exception cref="InvalidDataException">The framework manifest is not valid.</exception>
    public static Translator Create(TranslatorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        using Stream Manifest = FrameworkResources.Open(FrameworkResources.ManifestName);

        return Create(options, Manifest, LoadedCatalogVersion);
    }

    /// <summary>
    /// Creates a translator with a framework manifest.
    /// </summary>
    /// <param name="options">The options of the translation.</param>
    /// <param name="manifest">The stream that holds the framework manifest.</param>
    /// <param name="loadedCatalogVersion">The version of the contract catalog package that is loaded.</param>
    /// <returns>The translator.</returns>
    /// <exception cref="InvalidOperationException">The framework was built with another version of the contract catalog than <paramref name="loadedCatalogVersion"/>.</exception>
    /// <exception cref="InvalidDataException">The framework manifest is not valid.</exception>
    internal static Translator Create(TranslatorOptions options, Stream manifest, string loadedCatalogVersion)
    {
        FrameworkManifest Content = FrameworkManifestReader.Read(manifest);

        return Content.CatalogVersion == loadedCatalogVersion
            ? new Translator(options, new FrameworkDescription(Content))
            : throw new InvalidOperationException($"The framework was built with version {Content.CatalogVersion} of the contract catalog, but version {loadedCatalogVersion} is loaded.");
    }

    /// <summary>
    /// Gets the version of the package of an assembly, from its informational version without the build metadata that follows <c>+</c>.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The version, or <see cref="string.Empty"/> if the assembly has no informational version.</returns>
    internal static string GetPackageVersion(Assembly assembly)
    {
        string InformationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;

        return InformationalVersion.Split('+')[0];
    }
}
