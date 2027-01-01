namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>
/// Builds the CAWD framework: generates the declarations of the declared types, builds the Dafny library with the Dafny models, and writes the manifest (see
/// the Operations section of the specification).
/// </summary>
/// <param name="inputs">The inputs of the build.</param>
/// <param name="error">The writer of the error and warning messages.</param>
internal sealed partial class FrameworkBuilder(BuilderInputs inputs, TextWriter error)
{
    private const string LibraryFileName = "CawdFramework.doo";
    private const string ManifestFileName = "CawdFramework.json";

    // The Dafny models, completed with the members generated from the contract catalog.
    private ImmutableArray<DafnyModel> Models { get; set; } = inputs.Models;

    // The IDs of the members of modeled types that are generated in their model.
    private HashSet<string> ModelMemberSet { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Builds the framework, and copies the library and the manifest to the output directory.
    /// </summary>
    /// <returns>The exit code of the builder.</returns>
    public BuilderExitCode Run()
    {
        string TemporaryDirectory = Path.Combine(Path.GetTempPath(), $"CawdFramework-{Guid.NewGuid():N}");

        try
        {
            _ = Directory.CreateDirectory(TemporaryDirectory);
            Build(TemporaryDirectory);
            CopyOutput(TemporaryDirectory);
            return BuilderExitCode.Success;
        }
        catch (BuilderException args)
        {
            WriteError(args.Message);
            return args.ExitCode;
        }
        finally
        {
            DeleteDirectory(TemporaryDirectory);
        }
    }

    private void Build(string temporaryDirectory)
    {
        ManifestSource Source = ManifestSourceReader.Read(inputs.ManifestSource);
        CSharpCompilation References = LoadReferences();
        ImmutableArray<string> RuntimeAssemblies = GetRuntimeAssemblies();
        List<(ManifestType Declared, INamedTypeSymbol Symbol)> TypeList = ResolveTypes(Source, References);

        CheckAssemblies(Source, TypeList, RuntimeAssemblies);
        CheckFunctions(Source, References);
        AddExceptionClasses(TypeList, References, RuntimeAssemblies);
        CheckDerivableTypes(TypeList);
        CheckGeneratedBases(TypeList);
        CheckAcceptedTypes(Source, TypeList, References);

        FrameworkManifest Manifest = CreateManifest(Source, TypeList, RuntimeAssemblies, excludedMethods: []);

        Manifest = Manifest with { Functions = GetFunctionBodies(new FrameworkDescription(Manifest), Manifest.Functions, References) };

        FrameworkDescription Description = new(Manifest);
        List<string> ExcludedList = [];
        List<(string Path, string Content)> FileList = GenerateDeclarations(Description, References, TypeList, ExcludedList);

        // The functions generated in the models can have a precondition.
        Manifest = Manifest with { Functions = GetFunctionBodies(new FrameworkDescription(Manifest), Manifest.Functions, References) };

        FileList.AddRange(Models.Select(p => (p.Path, p.Content)));
        Manifest = Manifest with { ExcludedMethods = [.. ExcludedList.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)] };

        List<string> UntranslatedList = [];

        Manifest = Manifest with { MemberClauses = GetMemberClauses(new FrameworkDescription(Manifest), References, TypeList, UntranslatedList) };

        // The clauses and the probe of the derivable classes use the redeclarations of the members that the framework declares, so they are created with the
        // excluded methods.
        BuildLibrary(temporaryDirectory, FileList, CreateDerivableProbe(new FrameworkDescription(Manifest), TypeList));

        File.WriteAllBytes(Path.Combine(temporaryDirectory, ManifestFileName), ManifestWriter.Write(Manifest));
        File.WriteAllText(Path.Combine(temporaryDirectory, AuditFileName), CreateAuditReport(Description, References, Source.AcceptedTypes.Select(p => p.Id), UntranslatedList, inputs.ReferencePackVersion, inputs.CatalogVersion), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private void WriteError(string message)
        => error.WriteLine($"error: {message}");

    private void WriteWarning(string message)
        => error.WriteLine($"warning: {message}");

    // The library and the manifest are copied to the output directory, which is created if needed.
    private void CopyOutput(string temporaryDirectory)
    {
        try
        {
            _ = Directory.CreateDirectory(inputs.OutputDirectory);
            File.Copy(Path.Combine(temporaryDirectory, LibraryFileName), Path.Combine(inputs.OutputDirectory, LibraryFileName), overwrite: true);
            File.Copy(Path.Combine(temporaryDirectory, ManifestFileName), Path.Combine(inputs.OutputDirectory, ManifestFileName), overwrite: true);
            File.Copy(Path.Combine(temporaryDirectory, AuditFileName), Path.Combine(inputs.OutputDirectory, AuditFileName), overwrite: true);
        }
        catch (Exception args) when (args is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new BuilderException(BuilderExitCode.EnvironmentError, $"The files cannot be copied to '{inputs.OutputDirectory}': {args.Message}");
        }
    }

    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // A temporary directory that cannot be deleted, for example because Dafny still holds a file, is left to the system.
        }
    }
}
