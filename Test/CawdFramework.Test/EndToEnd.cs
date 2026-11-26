namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Translates programs with the framework embedded in the translation library, and verifies them with Dafny and the library of the framework.
internal static class EndToEnd
{
    public const string DataModelAssemblyName = "CSharpV.DataModel.Models";
    public const string DataModelDirectory = "DataModel.Models/";
    public const string ReferenceProgramFile = "ReferenceProgram.cs";

    private const string ResourcePrefix = "Resources/";
    private const string LibraryFileName = "CawdFramework.doo";

    // The polyfill that PolySharp generates in DataModel.Models for netstandard2.0, which records and init accessors need.
    private const string IsExternalInitPolyfill = "namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }";

    public static ImmutableArray<SyntaxTree> ReadSources(string path)
    {
        Assembly Tests = typeof(EndToEnd).Assembly;
        List<SyntaxTree> TreeList = [];

        foreach (string Name in Tests.GetManifestResourceNames().Where(p => p.Replace('\\', '/').StartsWith($"{ResourcePrefix}{path}", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using Stream Stream = Tests.GetManifestResourceStream(Name) ?? throw new InvalidOperationException($"The resource {Name} is missing.");
            using StreamReader Reader = new(Stream);

            TreeList.Add(CSharpSyntaxTree.ParseText(Reader.ReadToEnd(), path: Name));
        }

        return [.. TreeList];
    }

    public static CSharpCompilation CreateNetCompilation(string assemblyName, ImmutableArray<SyntaxTree> trees)
        => CreateCompilation(assemblyName, trees, Directory.GetFiles(Builder.ReferenceDirectory, "*.dll"));

    public static CSharpCompilation CreateNetStandardCompilation(string assemblyName, ImmutableArray<SyntaxTree> trees)
    {
        string Root = Program.GetPackageRoot();
        string[] PathList =
        [
            .. Directory.GetFiles(Path.Combine(Root, "netstandard.library", "2.0.3", "build", "netstandard2.0", "ref"), "*.dll"),
            Path.Combine(Root, "system.collections.immutable", "8.0.0", "lib", "netstandard2.0", "System.Collections.Immutable.dll"),
            Path.Combine(Root, "microsoft.bcl.hashcode", "6.0.0", "lib", "netstandard2.0", "Microsoft.Bcl.HashCode.dll"),
            Path.Combine(Root, "system.memory", "4.5.5", "lib", "netstandard2.0", "System.Memory.dll"),
            Path.Combine(Root, "system.runtime.compilerservices.unsafe", "6.0.0", "lib", "netstandard2.0", "System.Runtime.CompilerServices.Unsafe.dll"),
        ];

        return CreateCompilation(assemblyName, [.. trees, CSharpSyntaxTree.ParseText(IsExternalInitPolyfill)], PathList);
    }

    // The top-level types declared in the trees are translated, with the types they use.
    public static TranslationResult Translate(CSharpCompilation compilation, ImmutableArray<SyntaxTree> trees)
    {
        ISymbol[] Symbols = [.. trees.SelectMany(p => GetDeclaredTypes(compilation, p))];

        return TranslatorFactory.Create(new TranslatorOptions()).Translate(compilation, Symbols);
    }

    // The top-level types declared in a program that references MpfrDotNet are translated. The program must compile.
    public static TranslationResult TranslateWithMpfrDotNet(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = CreateNetCompilation("Sample", Trees).AddReferences(MetadataReference.CreateFromFile(Builder.MpfrDotNetPath));
        Diagnostic? Error = Compilation.GetDiagnostics().FirstOrDefault(p => p.Severity == DiagnosticSeverity.Error);

        return Error is null ? Translate(Compilation, Trees) : throw new InvalidOperationException($"The program doesn't compile: {Error}");
    }

    // Runs dafny verify on the translated files, with the library of the framework given with the --library option.
    public static int Verify(TranslationResult result, out string output)
    {
        string Directory = Builder.CreateTemporaryDirectory();

        try
        {
            string Library = Path.Combine(Directory, LibraryFileName);
            List<string> ArgumentList = ["verify", "--type-system-refresh", "--library", Library];

            WriteLibrary(Library);

            foreach (DafnyFile Translated in result.DafnyFiles)
            {
                string FilePath = Path.Combine(Directory, Translated.Name);

                File.WriteAllText(FilePath, Translated.Content);
                ArgumentList.Add(FilePath);
            }

            return RunDafny(ArgumentList, out output);
        }
        finally
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    private static CSharpCompilation CreateCompilation(string assemblyName, IEnumerable<SyntaxTree> trees, IEnumerable<string> referencePaths)
        => CSharpCompilation.Create(assemblyName,
                                    trees,
                                    referencePaths.Select(p => MetadataReference.CreateFromFile(p)),
                                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static IEnumerable<ISymbol> GetDeclaredTypes(CSharpCompilation compilation, SyntaxTree tree)
    {
        SemanticModel Model = compilation.GetSemanticModel(tree);

        return tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Where(p => p.Parent is not BaseTypeDeclarationSyntax).Select(p => Model.GetDeclaredSymbol(p)).OfType<ISymbol>();
    }

    private static void WriteLibrary(string path)
    {
        using Stream Library = Translator.OpenFrameworkLibrary();
        using FileStream Output = File.Create(path);

        Library.CopyTo(Output);
    }

    private static int RunDafny(List<string> argumentList, out string output)
    {
        ProcessStartInfo StartInfo = new("dafny") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };

        foreach (string Argument in argumentList)
            StartInfo.ArgumentList.Add(Argument);

        using Process Dafny = Process.Start(StartInfo) ?? throw new InvalidOperationException("Dafny didn't start.");
        System.Threading.Tasks.Task<string> Error = Dafny.StandardError.ReadToEndAsync();

        output = Dafny.StandardOutput.ReadToEnd() + Error.GetAwaiter().GetResult();
        Dafny.WaitForExit();
        return Dafny.ExitCode;
    }
}
