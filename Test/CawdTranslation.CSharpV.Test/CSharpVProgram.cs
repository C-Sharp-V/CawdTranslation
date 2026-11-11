namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// Compiles programs with the C#V compiler, translates them with the framework embedded in the translation library, and verifies them with Dafny.
internal static class CSharpVProgram
{
    private const string LibraryFileName = "CawdFramework.doo";

    private static string ReferenceDirectory { get; } = typeof(CSharpVProgram).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(p => p.Key == "ReferenceDirectory").Value ?? string.Empty;

    public static CSharpCompilation Compile(string source)
        => CSharpCompilation.Create("Sample",
                                    [CSharpSyntaxTree.ParseText(source)],
                                    Directory.GetFiles(ReferenceDirectory, "*.dll").Select(p => MetadataReference.CreateFromFile(p)),
                                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    // The top-level types declared in the compilation are translated, with the types they use.
    public static TranslationResult Translate(CSharpCompilation compilation)
    {
        Diagnostic[] ErrorList = [.. compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        if (ErrorList.Length > 0)
            throw new InvalidOperationException($"The program doesn't compile: {ErrorList[0]}");

        ISymbol[] Symbols = [.. compilation.SyntaxTrees.SelectMany(p => GetDeclaredTypes(compilation, p))];

        return TranslatorFactory.Create(new TranslatorOptions()).Translate(compilation, Symbols);
    }

    // Compiles, translates and verifies a program, and asserts that the translation succeeds and that Dafny verifies it.
    public static TranslationResult AssertVerifies(string source)
    {
        TranslationResult Result = Translate(Compile(source));

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
        return Result;
    }

    // Runs dafny verify on the translated files, with the library of the framework given with the --library option.
    public static int Verify(TranslationResult result, out string output)
    {
        string TemporaryDirectory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        _ = Directory.CreateDirectory(TemporaryDirectory);

        try
        {
            string Library = Path.Combine(TemporaryDirectory, LibraryFileName);
            List<string> ArgumentList = ["verify", "--type-system-refresh", "--library", Library];

            WriteLibrary(Library);

            foreach (DafnyFile Translated in result.DafnyFiles)
            {
                string FilePath = Path.Combine(TemporaryDirectory, Translated.Name);

                File.WriteAllText(FilePath, Translated.Content);
                ArgumentList.Add(FilePath);
            }

            return RunDafny(ArgumentList, out output);
        }
        finally
        {
            Directory.Delete(TemporaryDirectory, recursive: true);
        }
    }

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
