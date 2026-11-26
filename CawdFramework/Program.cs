namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using CSharpV.Cawd.Translation;
using CSharpV.Contracts.Catalog;

/// <summary>
/// The entry point of the framework builder.
/// </summary>
internal static class Program
{
    private const string ManifestSourceName = "ManifestSource.json";
    private const string ModelPrefix = "Models/";
    private const string ReferencePackVersionKey = "ReferencePackVersion";
    private const string MpfrDotNetVersionKey = "MpfrDotNetVersion";
    private const string UsageMessage = "error: Usage: CawdFrameworkBuilder <solution directory>";

    /// <summary>
    /// Builds the CAWD framework, and copies it to the resource directory of the translation library in the solution.
    /// </summary>
    /// <param name="args">The command-line arguments: the path of the solution.</param>
    /// <returns>The exit code of the builder.</returns>
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length != 1)
        {
            Console.Error.WriteLine(UsageMessage);
            return (int)BuilderExitCode.InvalidInput;
        }

        Assembly Builder = typeof(Program).Assembly;
        string ReferencePackVersion = GetMetadata(Builder, ReferencePackVersionKey);
        BuilderInputs Inputs = new(ReadResource(Builder, ManifestSourceName),
                                   ReadModels(Builder),
                                   GetReferenceDirectory(ReferencePackVersion),
                                   ReferencePackVersion,
                                   [GetMpfrDotNetPath(GetMetadata(Builder, MpfrDotNetVersionKey))],
                                   TranslatorFactory.GetPackageVersion(typeof(ContractCatalog).Assembly),
                                   DafnyCommand: "dafny",
                                   Path.Combine(args[0], "CawdTranslation", "Resources"));

        return (int)new FrameworkBuilder(Inputs, Console.Error).Run();
    }

    /// <summary>
    /// Gets the directory of the reference assemblies of a version of the reference pack, in the global packages folder of NuGet: the directory given by the
    /// <c>NUGET_PACKAGES</c> environment variable if it is set, and <c>.nuget/packages</c> in the profile directory of the user otherwise.
    /// </summary>
    /// <param name="referencePackVersion">The version of the reference pack.</param>
    /// <returns>The directory.</returns>
    public static string GetReferenceDirectory(string referencePackVersion)
        => Path.Combine(GetPackageRoot(), "microsoft.netcore.app.ref", referencePackVersion, "ref", "net10.0");

    /// <summary>
    /// Gets the path of the <c>MpfrDotNet</c> assembly of a version of the <c>dlebansais.MpfrDotNet</c> package, in the global packages folder of NuGet: its
    /// <c>netstandard2.0</c> assembly, which any project that references the package can use.
    /// </summary>
    /// <param name="mpfrDotNetVersion">The version of the package.</param>
    /// <returns>The path.</returns>
    public static string GetMpfrDotNetPath(string mpfrDotNetVersion)
        => Path.Combine(GetPackageRoot(), "dlebansais.mpfrdotnet", mpfrDotNetVersion, "lib", "netstandard2.0", "MpfrDotNet.dll");

    /// <summary>
    /// Gets the global packages folder of NuGet: the directory given by the <c>NUGET_PACKAGES</c> environment variable if it is set, and
    /// <c>.nuget/packages</c> in the profile directory of the user otherwise.
    /// </summary>
    /// <returns>The directory.</returns>
    public static string GetPackageRoot()
    {
        string? Configured = Environment.GetEnvironmentVariable("NUGET_PACKAGES");

        return string.IsNullOrEmpty(Configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages")
            : Configured;
    }

    // A version fixed in the project of the builder, such as that of the reference pack.
    private static string GetMetadata(Assembly builder, string key)
        => builder.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(p => p.Key == key)?.Value ?? string.Empty;

    private static string ReadResource(Assembly builder, string name)
    {
        using Stream Stream = builder.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The resource {name} is missing.");
        using StreamReader Reader = new(Stream);

        return Reader.ReadToEnd();
    }

    // The Dafny models are the resources whose name begins with the prefix of models, with the path that follows it.
    private static ImmutableArray<DafnyModel> ReadModels(Assembly builder)
    {
        List<DafnyModel> ModelList = [];

        foreach (string Name in builder.GetManifestResourceNames().Where(p => p.StartsWith(ModelPrefix, StringComparison.Ordinal)))
            ModelList.Add(new DafnyModel(Name[ModelPrefix.Length..].Replace('\\', '/'), ReadResource(builder, Name)));

        return [.. ModelList];
    }
}
