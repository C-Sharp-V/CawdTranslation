namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using NUnit.Framework;

// These tests verify with Dafny the declarations of external classes with members whose nullable annotations differ from those of the members that they override or implement,
// such as ToString. All the declarations of a method have the types of the first one, so the result of the override can be null in Dafny.
[TestFixture]
[Category("Features")]
internal class ExternalOverrideEndToEndTest
{
    // The contract catalog knows this assembly.
    private const string FakeAssemblyName = "fake0123456789";
    private const string ReaderInterface = "public interface IRead<T> { string? Read(T key); }";

    [Test]
    public void TestRuntimeClass()
        => AssertVerifies("System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); string? s = w.ToString(); return s is null ? 0 : s.Length;", []);

    // An override, an override of an override, an inherited override, and an override of an inherited override.
    [TestCase("public class Target { public override string ToString() => string.Empty; }")]
    [TestCase("public class First { public override string ToString() => string.Empty; } public class Target : First { public override string ToString() => string.Empty; }")]
    [TestCase("public class First { public override string ToString() => string.Empty; } public class Target : First { }")]
    [TestCase("public class First { public override string ToString() => string.Empty; } public class Second : First { } public class Target : Second { public override string ToString() => string.Empty; }")]
    public void TestOverride(string declarations)
        => AssertVerifies("Target t = new Target(); string? s = t.ToString(); return s is null ? 0 : s.Length;", [CreateFakeReference(declarations)]);

    // An implementation in the class, in its generic base class, and in the generic base class of an override.
    [TestCase("public class Target : IRead<int> { public string Read(int key) => string.Empty; }")]
    [TestCase("public class First<T> : IRead<T> { public string Read(T key) => string.Empty; } public class Target : First<int> { }")]
    [TestCase("public class First<T> : IRead<T> { public virtual string Read(T key) => string.Empty; } public class Target : First<int> { public override string Read(int key) => string.Empty; }")]
    public void TestImplementation(string declarations)
        => AssertVerifies("Target t = new Target(); string? s = t.Read(1); return s is null ? 0 : s.Length;", [CreateFakeReference($"{ReaderInterface} {declarations}")]);

    private static void AssertVerifies(string body, ImmutableArray<MetadataReference> references)
    {
        string Source = $$"""
            #nullable enable
            {{(references.IsEmpty ? string.Empty : "using Fake0123456789;")}}
            namespace Sample
            {
                public static class User
                {
                    public static int Use() { {{body}} }
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees).AddReferences(references);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(EndToEnd.Verify(Result, out string Output), Is.Zero, Output);
    }

    private static PortableExecutableReference CreateFakeReference(string declarations)
    {
        string Source = $$"""
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            namespace Fake0123456789
            {
                {{declarations}}
            }
            """;

        using MemoryStream Stream = new();
        EmitResult Result = EndToEnd.CreateNetCompilation(FakeAssemblyName, [CSharpSyntaxTree.ParseText(Source)]).Emit(Stream);

        Assert.That(Result.Diagnostics.Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return MetadataReference.CreateFromImage(Stream.ToArray());
    }
}
