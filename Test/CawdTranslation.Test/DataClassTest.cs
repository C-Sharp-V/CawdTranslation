namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal class DataClassTest
{
    [Test]
    public void TestCSharpIdentifier()
    {
        const string Source = "x";
        const string FullIdentifier = "M:My.Namespace.Foo.test(System.Int32)/x";

        CSharpIdentifier Identifier = new() { Source = Source, FullIdentifier = FullIdentifier };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifier.Source, Is.EqualTo(Source));
        Assert.That(Identifier.FullIdentifier, Is.EqualTo(FullIdentifier));
        Assert.That(CSharpIdentifier.Empty.Source, Is.Empty);
        Assert.That(CSharpIdentifier.Empty.FullIdentifier, Is.Empty);
    }

    [Test]
    public void TestCSharpIdentifierNull()
    {
        string NullString = Sample.CreateNull<string>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new CSharpIdentifier { Source = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new CSharpIdentifier { FullIdentifier = NullString }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestTokenMapping()
    {
        const string FilePath = "Foo.cs";
        TextSpan DafnySpan = new(10, 3);
        TextSpan CSharpSpan = new(20, 4);

        TokenMapping Mapping = new() { DafnySpan = DafnySpan, CSharpFilePath = FilePath, CSharpSpan = CSharpSpan };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Mapping.DafnySpan, Is.EqualTo(DafnySpan));
        Assert.That(Mapping.CSharpFilePath, Is.EqualTo(FilePath));
        Assert.That(Mapping.CSharpSpan, Is.EqualTo(CSharpSpan));
        Assert.That(TokenMapping.Empty.DafnySpan, Is.Default);
        Assert.That(TokenMapping.Empty.CSharpFilePath, Is.Empty);
        Assert.That(TokenMapping.Empty.CSharpSpan, Is.Default);
    }

    [Test]
    public void TestTokenMappingNull()
    {
        string NullString = Sample.CreateNull<string>();

        Assert.That(() => new TokenMapping { CSharpFilePath = NullString }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestDafnyFile()
    {
        const string Name = "c_985e960edf4f891a.dfy";
        const string Content = "class c_985e960edf4f891a {}";
        ImmutableArray<TokenMapping> TokenMap = [TokenMapping.Empty];

        DafnyFile File = new() { Name = Name, Content = Content, TokenMap = TokenMap };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Name, Is.EqualTo(Name));
        Assert.That(File.Content, Is.EqualTo(Content));
        Assert.That(File.TokenMap, Is.EqualTo(TokenMap));
        Assert.That(DafnyFile.Empty.Name, Is.Empty);
        Assert.That(DafnyFile.Empty.Content, Is.Empty);
        Assert.That(DafnyFile.Empty.TokenMap, Is.Empty);
    }

    [Test]
    public void TestDafnyFileDefaultTokenMap()
    {
        DafnyFile File = new() { TokenMap = default };

        Assert.That(File.TokenMap, Is.Empty);
    }

    [Test]
    public void TestDafnyFileNull()
    {
        string NullString = Sample.CreateNull<string>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new DafnyFile { Name = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new DafnyFile { Content = NullString }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestTrustedAssembly()
    {
        const string Name = "Sample.Package";
        Version Version = new(1, 2, 3, 4);
        Version ContractVersion = new(1, 2, 0, 0);

        TrustedAssembly Assembly = new() { Name = Name, Version = Version, ContractVersion = ContractVersion };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Assembly.Name, Is.EqualTo(Name));
        Assert.That(Assembly.Version, Is.EqualTo(Version));
        Assert.That(Assembly.ContractVersion, Is.EqualTo(ContractVersion));
        Assert.That(TrustedAssembly.Empty.Name, Is.Empty);
        Assert.That(TrustedAssembly.Empty.Version, Is.EqualTo(new Version()));
        Assert.That(TrustedAssembly.Empty.ContractVersion, Is.EqualTo(new Version()));
    }

    [Test]
    public void TestTrustedAssemblyNull()
    {
        string NullString = Sample.CreateNull<string>();
        Version NullVersion = Sample.CreateNull<Version>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new TrustedAssembly { Name = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new TrustedAssembly { Version = NullVersion }, Throws.ArgumentNullException);
        Assert.That(() => new TrustedAssembly { ContractVersion = NullVersion }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestTranslationResult()
    {
        ImmutableArray<DafnyFile> DafnyFiles = [DafnyFile.Empty];
        ImmutableDictionary<string, CSharpIdentifier> IdentifiersHashTable = ImmutableDictionary.Create<string, CSharpIdentifier>().Add("v_5d57c7d78a5c8281", CSharpIdentifier.Empty);
        Unsupported Feature = Unsupported.Create(UnsupportedCode.GotoCase, "goto case is not supported.", Location.None);
        Unsupported OtherFeature = Unsupported.Create(UnsupportedCode.Iterator, "yield is not supported.", Location.None);
        ImmutableArray<Unsupported> UnsupportedFeatures = [Feature, OtherFeature];
        ImmutableArray<TrustedAssembly> TrustedAssemblies = [TrustedAssembly.Empty];

        TranslationResult Result = new()
        {
            Status = TranslationStatus.Unsupported,
            DafnyFiles = DafnyFiles,
            IdentifiersHashTable = IdentifiersHashTable,
            UnsupportedFeatures = UnsupportedFeatures,
            TrustedAssemblies = TrustedAssemblies,
        };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.DafnyFiles, Is.EqualTo(DafnyFiles));
        Assert.That(Result.IdentifiersHashTable, Is.SameAs(IdentifiersHashTable));
        Assert.That(Result.UnsupportedFeatures, Is.EqualTo(UnsupportedFeatures));
        Assert.That(Result.UnsupportedFeature, Is.SameAs(Feature));
        Assert.That(Result.TrustedAssemblies, Is.EqualTo(TrustedAssemblies));
    }

    [Test]
    public void TestTranslationResultDefaults()
    {
        TranslationResult Result = new() { DafnyFiles = default, UnsupportedFeatures = default, TrustedAssemblies = default };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles, Is.Empty);
        Assert.That(Result.IdentifiersHashTable, Is.Empty);
        Assert.That(Result.UnsupportedFeatures, Is.Empty);
        Assert.That(Result.UnsupportedFeature, Is.SameAs(Unsupported.Empty));
        Assert.That(Result.TrustedAssemblies, Is.Empty);
        Assert.That(TranslationResult.Empty.Status, Is.EqualTo(TranslationStatus.Success));
    }

    [Test]
    public void TestTranslationResultNull()
    {
        ImmutableDictionary<string, CSharpIdentifier> NullTable = Sample.CreateNull<ImmutableDictionary<string, CSharpIdentifier>>();

        Assert.That(() => new TranslationResult { IdentifiersHashTable = NullTable }, Throws.ArgumentNullException);
    }
}
