namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using NUnit.Framework;

[TestFixture]
internal class FrameworkManifestReaderTest
{
    [Test]
    public void TestRead()
    {
        FrameworkManifest Expected = TestFramework.CreateManifest();
        using MemoryStream Stream = TestFramework.ToStream(TestFramework.ToJson(Expected));

        FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Manifest.CatalogVersion, Is.EqualTo(Expected.CatalogVersion));
        Assert.That(Manifest.ReferencePackVersion, Is.EqualTo(Expected.ReferencePackVersion));
        Assert.That(Manifest.RuntimeAssemblies, Is.EqualTo(Expected.RuntimeAssemblies));
        Assert.That(Manifest.ExternalAssemblies.Select(p => p.Name), Is.EqualTo([TestFramework.ExternalAssembly]));
        Assert.That(Manifest.ExternalAssemblies.SelectMany(p => p.Versions), Is.EqualTo(Expected.ExternalAssemblies.SelectMany(p => p.Versions)));
        Assert.That(Manifest.Assemblies, Is.EqualTo(Expected.Assemblies));
        Assert.That(Manifest.Types, Has.Length.EqualTo(Expected.Types.Length));
        Assert.That(Manifest.Types[5].Id, Is.EqualTo(Expected.Types[5].Id));
        Assert.That(Manifest.Types[5].Assembly, Is.EqualTo(Expected.Types[5].Assembly));
        Assert.That(Manifest.Types[5].BaseClass, Is.EqualTo(Expected.Types[5].BaseClass));
        Assert.That(Manifest.Types[5].Interfaces, Is.EqualTo(Expected.Types[5].Interfaces));
        Assert.That(Manifest.Types[5].IsCollection, Is.True);
        Assert.That(Manifest.Types[4].IsModeled, Is.True);
        Assert.That(Manifest.Types[1].BaseClass, Is.Null);
        Assert.That(Manifest.Functions, Is.EqualTo(Expected.Functions));
        Assert.That(Manifest.MemberClauses.Select(p => p.Id), Is.EqualTo(Expected.MemberClauses.Select(p => p.Id)));
        Assert.That(Manifest.MemberClauses.SelectMany(p => p.Clauses), Is.EqualTo(Expected.MemberClauses.SelectMany(p => p.Clauses)));
        Assert.That(Manifest.ExcludedMethods, Is.EqualTo(Expected.ExcludedMethods));
    }

    [Test]
    public void TestNotJson()
    {
        using MemoryStream Stream = TestFramework.ToStream("not a manifest");

        Assert.That(() => FrameworkManifestReader.Read(Stream),
                    Throws.TypeOf<InvalidDataException>().With.Message.StartsWith("The framework manifest is not valid JSON: "));
    }

    [Test]
    public void TestRootNotObject()
    {
        using MemoryStream Stream = TestFramework.ToStream(new JsonArray());

        AssertInvalid(Stream, "The value of $ in the framework manifest is not an object.");
    }

    [TestCase("CatalogVersion")]
    [TestCase("ReferencePackVersion")]
    [TestCase("RuntimeAssemblies")]
    [TestCase("ExternalAssemblies")]
    [TestCase("Assemblies")]
    [TestCase("Types")]
    [TestCase("Functions")]
    [TestCase("MemberClauses")]
    [TestCase("ExcludedMethods")]
    public void TestMissingRootProperty(string name)
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        _ = Root.Remove(name);
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, $"The framework manifest has no property $.{name}.");
    }

    [TestCase("Types", 0, "Assembly")]
    [TestCase("Types", 0, "BaseClass")]
    [TestCase("Types", 0, "IsModeled")]
    [TestCase("Types", 0, "HasDefault")]
    [TestCase("Assemblies", 1, "ContractVersion")]
    [TestCase("ExternalAssemblies", 0, "Name")]
    [TestCase("ExternalAssemblies", 0, "Versions")]
    [TestCase("Functions", 1, "ReadsNoState")]
    [TestCase("Functions", 1, "HasBody")]
    [TestCase("Functions", 1, "HasPrecondition")]
    [TestCase("MemberClauses", 0, "Clauses")]
    public void TestMissingItemProperty(string arrayName, int index, string name)
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        _ = GetItem(Root, arrayName, index).Remove(name);
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, $"The framework manifest has no property $.{arrayName}[{index}].{name}.");
    }

    [Test]
    public void TestUnknownRootProperty()
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        Root["Extra"] = true;
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, "The framework manifest has an unknown property $.Extra.");
    }

    [Test]
    public void TestUnknownItemProperty()
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        GetItem(Root, "Types", 2)["Fields"] = new JsonArray();
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, "The framework manifest has an unknown property $.Types[2].Fields.");
    }

    [Test]
    public void TestPropertyNamesAreCaseSensitive()
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        JsonNode? Value = Root["CatalogVersion"];
        _ = Root.Remove("CatalogVersion");
        Root["catalogVersion"] = Value;
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, "The framework manifest has no property $.CatalogVersion.");
    }

    [Test]
    public void TestWrongTypes()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        AssertWrongType(p => p["CatalogVersion"] = 3, "The value of $.CatalogVersion in the framework manifest is not a string.");
        AssertWrongType(p => p["RuntimeAssemblies"] = "System.Runtime", "The value of $.RuntimeAssemblies in the framework manifest is not an array.");
        AssertWrongType(p => p["RuntimeAssemblies"] = new JsonArray(1), "The value of $.RuntimeAssemblies[0] in the framework manifest is not a string.");
        AssertWrongType(p => p["Types"] = new JsonArray("T:System.String"), "The value of $.Types[0] in the framework manifest is not an object.");
        AssertWrongType(p => GetItem(p, "Types", 3)["IsCollection"] = "false", "The value of $.Types[3].IsCollection in the framework manifest is not a Boolean.");
        AssertWrongType(p => GetItem(p, "Types", 3)["BaseClass"] = false, "The value of $.Types[3].BaseClass in the framework manifest is not a string or null.");
        AssertWrongType(p => GetItem(p, "Types", 3)["Id"] = null, "The value of $.Types[3].Id in the framework manifest is not a string.");
        AssertWrongType(p => GetItem(p, "Assemblies", 0)["ContractVersion"] = "ten", "The value of $.Assemblies[0].ContractVersion in the framework manifest is not a version or null.");
        AssertWrongType(p => GetItem(p, "Assemblies", 0)["ContractVersion"] = 10, "The value of $.Assemblies[0].ContractVersion in the framework manifest is not a string or null.");
        AssertWrongType(p => GetItem(p, "ExternalAssemblies", 0)["Versions"] = new JsonArray("1.1.1.18", "one"), "The value of $.ExternalAssemblies[0].Versions[1] in the framework manifest is not a version.");
        AssertWrongType(p => GetItem(p, "ExternalAssemblies", 0)["Versions"] = new JsonArray(1), "The value of $.ExternalAssemblies[0].Versions[0] in the framework manifest is not a version.");
        AssertWrongType(p => GetItem(p, "ExternalAssemblies", 0)["Versions"] = "1.1.1.18", "The value of $.ExternalAssemblies[0].Versions in the framework manifest is not an array.");
    }

    [Test]
    public void TestDuplicates()
    {
        FrameworkManifest Manifest = TestFramework.CreateManifest();

        using IDisposable Scope = Assert.EnterMultipleScope();
        AssertInvalid(Manifest with { Types = Manifest.Types.Add(Manifest.Types[0]) }, $"The framework manifest lists the type {TestFramework.StringId} twice.");
        AssertInvalid(Manifest with { Functions = Manifest.Functions.Add(Manifest.Functions[0]) }, $"The framework manifest lists the function {TestFramework.SubstringId} twice.");
        AssertInvalid(Manifest with { MemberClauses = Manifest.MemberClauses.Add(Manifest.MemberClauses[0]) }, $"The framework manifest lists the member with clauses {TestFramework.ListAddId} twice.");
        AssertInvalid(Manifest with { Assemblies = Manifest.Assemblies.Add(new("SYSTEM.RUNTIME", null)) }, "The framework manifest lists the assembly SYSTEM.RUNTIME twice.");
        AssertInvalid(Manifest with { ExternalAssemblies = Manifest.ExternalAssemblies.Add(new("MPFRDOTNET", [])) }, "The framework manifest lists the external assembly MPFRDOTNET twice.");
    }

    [Test]
    public void TestTypeAssemblyNotListed()
    {
        FrameworkManifest Manifest = TestFramework.CreateManifest();

        AssertInvalid(Manifest with { Assemblies = Manifest.Assemblies.RemoveAt(1) },
                      $"The assembly {TestFramework.CollectionsAssembly} of the type {TestFramework.ListId} is not in the Assemblies of the framework manifest.");
    }

    private static JsonObject GetItem(JsonObject root, string arrayName, int index)
        => root[arrayName]?[index]?.AsObject() ?? throw new ArgumentException($"The manifest has no item {arrayName}[{index}].", nameof(index));

    private static void AssertWrongType(Action<JsonObject> change, string expected)
    {
        JsonObject Root = TestFramework.ToJson(TestFramework.CreateManifest());
        change(Root);
        using MemoryStream Stream = TestFramework.ToStream(Root);

        AssertInvalid(Stream, expected);
    }

    private static void AssertInvalid(FrameworkManifest manifest, string expected)
    {
        using MemoryStream Stream = TestFramework.ToStream(TestFramework.ToJson(manifest));

        AssertInvalid(Stream, expected);
    }

    private static void AssertInvalid(Stream stream, string expected)
        => Assert.That(() => FrameworkManifestReader.Read(stream), Throws.TypeOf<InvalidDataException>().With.Message.EqualTo(expected));
}
