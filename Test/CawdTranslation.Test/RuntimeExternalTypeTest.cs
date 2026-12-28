namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class RuntimeExternalTypeTest
{
    // The contract catalog knows version 10.0.0.0 of the assemblies of the reference pack.
    private const string RuntimeAssemblyName = "System.Runtime";
    private const string RuntimeVersion = "10.0.0.0";
    private const string EnumBody = "System.DayOfWeek d = System.DayOfWeek.Monday; return d == System.DayOfWeek.Sunday ? 0 : 1;";
    private const string EnumUnsupported = "CAWD1002: The type System.DayOfWeek has no source, and is not declared in the CAWD framework.";

    [Test]
    public void TestEnum()
    {
        TranslationResult Result = Translate(Sample.CreateNetCompilation(CreateSource(EnumBody)));
        string DayOfWeek = Names.Get(IdentifierKind.Enum, "T:System.DayOfWeek");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{DayOfWeek}.dfy").Content, Is.EqualTo($"newtype {DayOfWeek} = int32\n"), "A .NET type that the framework doesn't declare is an external type.");
        Assert.That(Result.TrustedAssemblies.Select(p => (p.Name, p.Version, p.ContractVersion)), Is.EqualTo([(RuntimeAssemblyName, new Version(RuntimeVersion), new Version(RuntimeVersion))]));
    }

    [Test]
    public void TestClass()
    {
        TranslationResult Result = Translate(Sample.CreateNetCompilation(CreateSource("r.NextBytes(new System.Span<byte>(new byte[2])); return r.Next(10);", "System.Random r")));
        string Random = Names.Get(IdentifierKind.Class, "T:System.Random");
        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Random}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Method, "Next(System.Int32)")));
        Assert.That(Content, Does.Contain(Names.Get(IdentifierKind.Method, "NextBytes(System.Span{System.Byte})")), "A member that uses Span<T>, which the framework declares, is declared.");
        Assert.That(Result.DafnyFiles.Select(p => p.Name), Has.None.EqualTo($"{Names.Get(IdentifierKind.Class, "T:System.String")}.dfy"), "A type declared in the framework keeps its declaration.");
    }

    // The contract of HashData refers to the name of the algorithm, which the translated code doesn't read.
    [Test]
    public void TestMemberUsedByContract()
    {
        const string Parameters = "System.Security.Cryptography.HashAlgorithmName n";
        const string TypeId = "T:System.Security.Cryptography.HashAlgorithmName";
        string GetName = Names.Get(IdentifierKind.Method, "get_Name");
        TranslationResult Result = Translate(Sample.CreateNetCompilation(CreateSource("_ = System.Security.Cryptography.CryptographicOperations.HashData(n, new byte[1]); return 0;", Parameters)));
        TranslationResult UnusedResult = Translate(Sample.CreateNetCompilation(CreateSource("return 0;", Parameters)));
        string FileName = $"{Names.Get(IdentifierKind.Datatype, TypeId)}.dfy";
        string ClassName = $"{Names.Get(IdentifierKind.Class, "T:System.Security.Cryptography.CryptographicOperations")}.dfy";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Result.DafnyFiles.Single(p => p.Name == ClassName).Content, Does.Match($"requires .*{GetName}\\(\\)"));
        Assert.That(Result.DafnyFiles.Single(p => p.Name == FileName).Content, Does.Contain($" {GetName}(): "), "A member that a clause refers to is declared.");
        Assert.That(UnusedResult.DafnyFiles.Single(p => p.Name == FileName).Content, Does.Not.Contain(GetName));
    }

    [Test]
    public void TestMemberOfUndeclaredBase()
    {
        TranslationResult Result = Translate(Sample.CreateNetCompilation(CreateSource("return typeof(string).Name.Length;")));

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.EqualTo(["CAWD1002: The member System.Reflection.MemberInfo.Name.get of the external type System.Reflection.MemberInfo is used through System.Type, which doesn't derive from it in the CAWD framework."]), "The framework declares System.Type without its base class.");
    }

    [Test]
    public void TestBuiltInType()
    {
        TranslationResult Result = Translate(Sample.CreateNetCompilation(CreateSource("return Flag ? 1 : 0; }\nprivate static bool Flag;\nprivate static void Nothing() {")));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.TrustedAssemblies, Is.Empty, "A built-in type is not an external type.");
    }

    [TestCase("System.Runtime.CompilerServices.DefaultInterpolatedStringHandler h = new System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(0, 0); return 0;", "", "CAWD1001: The structure System.Runtime.CompilerServices.DefaultInterpolatedStringHandler is a ref struct.")]
    [TestCase("return 0;", "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler h", "CAWD1014: The structure System.Runtime.CompilerServices.DefaultInterpolatedStringHandler is not readonly.")]
    public void TestRefStruct(string body, string parameters, string expected)
        => Assert.That(Translate(Sample.CreateNetCompilation(CreateSource(body, parameters))).UnsupportedFeature.Message, Is.EqualTo(expected));

    [Test]
    public void TestBuildingFramework()
    {
        Compilation Compilation = Sample.CreateNetCompilation(CreateSource(EnumBody));
        using TranslationSession Session = new(new TranslatorOptions(), TestFramework.CreateDescription(), [Compilation], isBuildingFramework: true);
        TranslationResult Result = Session.Run([GetUser(Compilation)]);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo(EnumUnsupported), "A .NET type is never an external type when the framework is built.");
    }

    [Test]
    public void TestNetStandard()
        => Assert.That(Translate(Sample.CreateNetStandardCompilation(CreateSource(EnumBody))).UnsupportedFeature.Message, Is.EqualTo(EnumUnsupported), "The contract catalog doesn't know netstandard.");

    private static string CreateSource(string body, string parameters = "")
        => $$"""
            #nullable enable
            namespace App
            {
                public static class User
                {
                    public static int Use({{parameters}}) { {{body}} }
                }
            }
            """;

    private static TranslationResult Translate(Compilation compilation)
        => new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([compilation], [GetUser(compilation)]);

    private static INamedTypeSymbol GetUser(Compilation compilation)
        => compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");
}
