namespace CSharpV.Cawd.Translation.Test;

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class TranslatorTest
{
    private const string MissingFrameworkMessage = "The CAWD framework is missing: run the framework builder, then build the translation library again.";

    [Test]
    public void TestFactoryNullOptions()
    {
        TranslatorOptions NullOptions = Sample.CreateNull<TranslatorOptions>();

        Assert.That(() => TranslatorFactory.Create(NullOptions),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("options"));
    }

    [Test]
    public void TestFactoryWithEmbeddedFramework()
        => Assert.That(() => TranslatorFactory.Create(new TranslatorOptions()), Throws.Nothing);

    [Test]
    public void TestOpenFrameworkLibrary()
    {
        using Stream Library = Translator.OpenFrameworkLibrary();
        using ZipArchive Archive = new(Library, ZipArchiveMode.Read);

        Assert.That(Archive.Entries.Select(p => p.FullName), Is.EqualTo(["manifest.toml", "program"]), "The library is a Dafny library file.");
    }

    [Test]
    public void TestMissingFrameworkResource()
        => Assert.That(() => FrameworkResources.Open("Missing.doo"), Throws.InvalidOperationException.With.Message.EqualTo(MissingFrameworkMessage));

    [Test]
    public void TestNullCompilation()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        Compilation NullCompilation = Sample.CreateNull<Compilation>();

        Assert.That(() => Translator.Translate(NullCompilation, []),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("compilation"));
    }

    [Test]
    public void TestEmptyCompilations()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());

        Assert.That(() => Translator.Translate([], []),
                    Throws.ArgumentException.With.Message.StartsWith("The list of compilations is empty.")
                                            .And.Property(nameof(ArgumentException.ParamName)).EqualTo("compilations"));
    }

    [Test]
    public void TestNullElementInCompilations()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        Compilation NullCompilation = Sample.CreateNull<Compilation>();

        Assert.That(() => Translator.Translate([Sample.CreateCompilation(), NullCompilation], []),
                    Throws.ArgumentException.With.Message.StartsWith("The list of compilations contains a null element.")
                                            .And.Property(nameof(ArgumentException.ParamName)).EqualTo("compilations"));
    }

    [TestCase("Sample.Assembly", "Sample.Assembly")]
    [TestCase("Sample.Assembly", "SAMPLE.assembly")]
    public void TestDuplicateCompilations(string firstName, string secondName)
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());

        Assert.That(() => Translator.Translate([Sample.CreateCompilation(firstName), Sample.CreateCompilation(secondName)], []),
                    Throws.ArgumentException.With.Message.StartsWith($"The list of compilations contains two compilations of the assembly {secondName} 0.0.0.0.")
                                            .And.Property(nameof(ArgumentException.ParamName)).EqualTo("compilations"));
    }

    [Test]
    public void TestSameNameOtherVersion()
    {
        const string VersionAttribute = """[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]""";

        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        Compilation First = Sample.CreateCompilation();
        Compilation Second = Sample.CreateCompilation(source: VersionAttribute);

        TranslationResult Result = Translator.Translate([First, Second], []);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
    }

    [Test]
    public void TestOtherNameSameVersion()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        Compilation First = Sample.CreateCompilation();
        Compilation Second = Sample.CreateCompilation("Sample.Other");

        TranslationResult Result = Translator.Translate([First, Second], []);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
    }

    [Test]
    public void TestNullSymbol()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        ISymbol NullSymbol = Sample.CreateNull<ISymbol>();

        Assert.That(() => Translator.Translate(Sample.CreateCompilation(), [NullSymbol]),
                    Throws.ArgumentException.With.Message.StartsWith("The list of symbols contains a null element.")
                                            .And.Property(nameof(ArgumentException.ParamName)).EqualTo("symbols"));
    }

    [Test]
    public void TestNoSymbol()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());

        TranslationResult Result = Translator.Translate(Sample.CreateCompilation(), []);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles, Is.Empty);
        Assert.That(Result.IdentifiersHashTable, Is.Empty);
        Assert.That(Result.TrustedAssemblies, Is.Empty);
    }

    [Test]
    public void TestSymbolThatIsNotAType()
    {
        Translator Translator = new(new TranslatorOptions(), TestFramework.CreateDescription());
        Compilation Compilation = Sample.CreateCompilation();

        TranslationResult Result = Translator.Translate(Compilation, [Compilation.Assembly]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Code, Is.EqualTo(UnsupportedCode.UnsupportedSymbolKind));
    }
}
