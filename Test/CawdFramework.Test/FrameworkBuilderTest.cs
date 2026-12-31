namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using NUnit.Framework;

[TestFixture]
internal class FrameworkBuilderTest
{
    private const string Source = """
        {
          "ExternalAssemblies": [],
          "Types": [
            { "Id": "T:System.Version", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": false, "HasDefault": false },
            { "Id": "T:System.IDisposable", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": false, "HasDefault": false },
            { "Id": "T:System.IO.IOException", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": false, "HasDefault": false },
            { "Id": "T:System.HashCode", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": true, "HasDefault": false }
          ],
          "Functions": [
            { "Id": "M:System.Version.get_Major", "ReadsNoState": true }
          ],
          "AcceptedTypes": []
        }
        """;

    private const string SetCapacityConstructorId = "M:System.Collections.Generic.HashSet`1.#ctor(System.Int32)";

    private const string DerivableSetSource = """
        {
          "ExternalAssemblies": [],
          "Types": [
            { "Id": "T:System.Collections.Generic.HashSet`1", "BaseClass": null, "Interfaces": [], "IsCollection": true, "ElementsReadsNoState": false, "IsDerivable": true, "IsModeled": true, "HasDefault": false }
          ],
          "Functions": [],
          "AcceptedTypes": []
        }
        """;

    private const string MathSource = """
        {
          "ExternalAssemblies": [],
          "Types": [
            { "Id": "T:System.MathF", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": true, "HasDefault": false }
          ],
          "Functions": [
            { "Id": "M:System.MathF.Abs(System.Single)", "ReadsNoState": true },
            { "Id": "M:System.MathF.Round(System.Single,System.Int32)", "ReadsNoState": true }
          ],
          "AcceptedTypes": []
        }
        """;

    [Test]
    [Category("Builder")]
    public void TestBuild()
    {
        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            string CombineName = Builder.GetName(IdentifierKind.Method, "Combine``2(``0,``1)");
            DafnyModel HashCodeModel = new("System.Runtime/HashCode.dfy", $"datatype {Builder.GetName(IdentifierKind.Datatype, "T:System.HashCode")} = HashCode()\n{{\n    static method {CombineName}<T1, T2>(value1: T1, value2: T2) returns (result: int32)\n}}\n");
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Source, Output, Builder.Prelude, HashCodeModel), out string Messages);
            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);
            ManifestType Version = Manifest.Types.Single(p => p.Id == "T:System.Version");
            ManifestType Exception = Manifest.Types.Single(p => p.Id == "T:System.Exception");
            ManifestType InvalidOperation = Manifest.Types.Single(p => p.Id == "T:System.InvalidOperationException");

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);
            Assert.That(new FileInfo(Path.Combine(Output, "CawdFramework.doo")).Length, Is.GreaterThan(0));
            Assert.That(File.ReadAllText(Path.Combine(Output, "CawdFramework-Audit.md")), Does.StartWith($"# CAWD Framework Audit\r\n\r\nReference pack: {Builder.ReferencePackVersion}\r\nContract catalog: 1.2.3\r\n"));
            Assert.That(File.ReadAllText(Path.Combine(Output, "CawdFramework-Audit.md")), Does.Not.Contain("`` T:System.InvalidOperationException ``").And.Contain("- `` T:System.IO.Stream `` (System.Runtime)"), "The exception classes are declared, and not audited.");
            Assert.That(Manifest.CatalogVersion, Is.EqualTo("1.2.3"));
            Assert.That(Manifest.ReferencePackVersion, Is.EqualTo(Builder.ReferencePackVersion));
            Assert.That(Manifest.RuntimeAssemblies, Has.Member("System.Runtime").And.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            Assert.That(Version.Assembly, Is.EqualTo("System.Runtime"));
            Assert.That(Manifest.Assemblies.Select(p => p.Name), Has.Member("System.Runtime"));
            Assert.That(Manifest.Types.Select(p => p.Id), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            Assert.That(Manifest.Functions.Select(p => p.Id), Is.EqualTo(["M:System.Version.get_Major"]));
            Assert.That((Exception.BaseClass, Exception.IsDerivable), Is.EqualTo(((string?)null, true)), "System.Exception is declared as a derivable class.");
            Assert.That((InvalidOperation.BaseClass, InvalidOperation.IsDerivable), Is.EqualTo(("System.SystemException", true)), "An exception class has its base class in .NET.");
            Assert.That(Manifest.Types.Where(p => p.Id == "T:System.IO.IOException").Select(p => (p.BaseClass, p.IsDerivable)), Is.EqualTo([((string?)null, true)]), "An exception class that the manifest source lists keeps its values, and is derivable.");
            Assert.That(Manifest.ExcludedMethods, Has.Member("M:System.Version.#ctor(System.String)").And.Member("M:System.Version.op_Equality(System.Version,System.Version)"));
            Assert.That(Manifest.ExcludedMethods, Has.Member("M:System.HashCode.ToHashCode").And.No.Member("M:System.HashCode.Combine``2(``0,``1)"), "The members of a modeled type that its model doesn't declare are excluded.");
            Assert.That(Manifest.ExcludedMethods, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
            Assert.That(Messages, Does.Contain("warning: 'M:System.Version.#ctor(System.String)' is excluded: CAWD1002: ").And.Contain("warning: 'M:System.Version.op_Equality(System.Version,System.Version)' is excluded: CAWD2019: "));
            Assert.That(Messages, Does.Not.Contain("HashCode"), "No warning is reported for a member of a modeled type.");
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    [Category("Builder")]
    public void TestModelNamesOfEachType()
    {
        const string CollectionSource = """
            {
              "ExternalAssemblies": [],
              "Types": [
                { "Id": "T:System.Collections.Generic.List`1", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": true, "HasDefault": false },
                { "Id": "T:System.Collections.Generic.HashSet`1", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": true, "HasDefault": false }
              ],
              "Functions": [],
              "AcceptedTypes": []
            }
            """;

        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            string AddName = Builder.GetName(IdentifierKind.Method, "Add(`0)");
            string ListName = Builder.GetName(IdentifierKind.Trait, "T:System.Collections.Generic.List`1");
            string SetName = Builder.GetName(IdentifierKind.Trait, "T:System.Collections.Generic.HashSet`1");

            // Add(`0) is declared for List<T>, and is not a member of HashSet<T>, whose declaration has no body, although its Add method has the same name.
            DafnyModel ListModel = new("System.Collections/List.dfy", $"trait {ListName}<T> extends object\n{{\n    method {AddName}(item: T)\n}}\n");
            DafnyModel SetModel = new("System.Collections/HashSet.dfy", $"// A set {{ with no members.\ndatatype {SetName}<T> = Empty\nfunction Zero(): int32\n{{\n    0\n}}\n");
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(CollectionSource, Output, Builder.Prelude, ListModel, SetModel), out string Messages);
            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);
            Assert.That(Manifest.ExcludedMethods, Has.Member("M:System.Collections.Generic.HashSet`1.Add(`0)").And.No.Member("M:System.Collections.Generic.List`1.Add(`0)"));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    // The members that the model of System.MathF doesn't declare are generated where its comment is, with the clauses of the contract catalog.
    [Test]
    [Category("Builder")]
    public void TestModelMembers()
    {
        const string AbsId = "M:System.MathF.Abs(System.Single)";
        const string RoundId = "M:System.MathF.Round(System.Single,System.Int32)";
        const string RoundModeId = "M:System.MathF.Round(System.Single,System.MidpointRounding)";

        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            // The functions of the floating-point model that the clauses of the catalog use, without body.
            string[] ComparisonNames = ["FloatLess", "FloatLessOrEqual", "FloatGreater", "FloatGreaterOrEqual", "FloatEqual", "FloatNotEqual"];
            string Comparisons = string.Concat(ComparisonNames.Select(p => $"predicate {p}(x: FloatValue, y: FloatValue)\n"));
            DafnyModel FloatModel = new("Test/Float.dfy", $"{Comparisons}function Literal32(v: real, m: int, k: int): float32\n");
            DafnyModel MathModel = CreateMathModel("// <members of System.MathF>");
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(MathSource, Output, Builder.Prelude, FloatModel, MathModel), out string Messages);

            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);

            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Manifest.Functions.Select(p => (p.Id, p.HasBody, p.HasPrecondition)), Is.EqualTo([(AbsId, true, false), (RoundId, false, true)]));
            Assert.That(Manifest.MemberClauses.Where(p => p.Id == AbsId), Is.Empty, "A member that the model declares has no clause from the catalog.");
            Assert.That(Manifest.MemberClauses.Where(p => p.Id == RoundId).SelectMany(p => p.Clauses), Has.Some.StartsWith("requires "));
            Assert.That(Manifest.ExcludedMethods.Where(p => p.StartsWith("M:System.MathF.", StringComparison.Ordinal)), Has.Member(RoundModeId).And.No.Member("M:System.MathF.Sqrt(System.Single)").And.No.Member(RoundId));
            Assert.That(Messages, Does.Contain($"warning: '{RoundModeId}' is excluded: CAWD1002: "));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [TestCase("// <members of System.Math>", TestName = "The type is not in the manifest.")]
    [TestCase("// <members of MathF>", TestName = "The name of the type is not complete.")]
    public void TestModelMembersOfUnknownType(string comment)
    {
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(MathSource, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, CreateMathModel(comment)), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith("error: 'System.Runtime/MathF.dfy' asks for the members of a type that is not a modeled type of the manifest" + Environment.NewLine));
    }

    // Only the members of static classes are generated: the declaration of an instance member depends on how the model declares its type.
    [Test]
    public void TestModelMembersOfInstanceType()
    {
        string HashCodeName = Builder.GetName(IdentifierKind.Datatype, "T:System.HashCode");
        DafnyModel HashCodeModel = new("System.Runtime/HashCode.dfy", $"datatype {HashCodeName} = HashCode()\n{{\n    // <members of System.HashCode>\n}}\n");
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Source, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, HashCodeModel), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith("error: the members of 'T:System.HashCode' cannot be generated in its model: it is not a static class" + Environment.NewLine));
    }

    private static DafnyModel CreateMathModel(string comment)
        => new("System.Runtime/MathF.dfy", $"trait {Builder.GetName(IdentifierKind.Trait, "T:System.MathF")} extends object\n{{\n    static function {Builder.GetName(IdentifierKind.Method, "Abs(System.Single)")}(x: float32): float32\n    {{\n        x\n    }}\n\n    {comment}\n}}\n");

    [Test]
    public void TestModelNameNotOfTheType()
    {
        string HashCodeName = Builder.GetName(IdentifierKind.Datatype, "T:System.HashCode");
        string CombineName = Builder.GetName(IdentifierKind.Method, "Combine``2(``0,``1)");
        DafnyModel HashCodeModel = new("System.Runtime/HashCode.dfy", $"datatype {HashCodeName} = HashCode()\n{{\n    static method {CombineName}<T1, T2>(value1: T1, value2: T2) returns (result: int32)\n    static function Helper(): int32 {{ 0 }}\n}}\n");
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Source, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, HashCodeModel), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith("error: 'Helper' in 'System.Runtime/HashCode.dfy' is not the name of a member of 'T:System.HashCode'" + Environment.NewLine));
    }

    [TestCase("BoundedSeq<T>", BuilderExitCode.Success)]
    [TestCase("seq<T>", BuilderExitCode.InvalidInput)]
    [Category("Builder")]
    public void TestDerivableModel(string elementsType, BuilderExitCode expected)
    {
        const string SetSource = """
            {
              "ExternalAssemblies": [],
              "Types": [
                { "Id": "T:System.Collections.Generic.HashSet`1", "BaseClass": null, "Interfaces": [], "IsCollection": true, "ElementsReadsNoState": false, "IsDerivable": true, "IsModeled": true, "HasDefault": false }
              ],
              "Functions": [
                { "Id": "M:System.Collections.Generic.HashSet`1.Contains(`0)", "ReadsNoState": false },
                { "Id": "M:System.Collections.Generic.HashSet`1.get_Count", "ReadsNoState": false }
              ],
              "AcceptedTypes": []
            }
            """;

        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            string SetName = Builder.GetName(IdentifierKind.Trait, "T:System.Collections.Generic.HashSet`1");
            string ContainsName = Builder.GetName(IdentifierKind.Method, "Contains(`0)");
            string CountName = Builder.GetName(IdentifierKind.Method, "get_Count");
            string Model = $"type BoundedSeq<T> = s: seq<T> | |s| < 0x8000_0000 witness []\ntrait {SetName}<T> extends object\n{{\n    function Elements(): {elementsType}\n        reads this\n    function {ContainsName}(item: T): bool\n        reads this\n    function {CountName}(): int32\n        reads this\n    {{\n        0\n    }}\n}}\n";
            DafnyModel SetModel = new("System.Collections/HashSet.dfy", Model);
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(SetSource, Output, Builder.Prelude, SetModel), out string Messages);

            Assert.That(ExitCode, Is.EqualTo(expected), Messages);

            if (expected != BuilderExitCode.Success)
            {
                Assert.That(Messages, Does.EndWith("error: The Dafny models of the derivable classes don't declare the members that the translation library redeclares" + Environment.NewLine));
                return;
            }

            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            Assert.That(Manifest.Functions.Select(p => (p.Id, p.HasBody)), Is.EqualTo([("M:System.Collections.Generic.HashSet`1.Contains(`0)", false), ("M:System.Collections.Generic.HashSet`1.get_Count", true)]));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    [Category("Builder")]
    public void TestDerivableModelClauses()
    {
        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            string Item = Builder.GetName(IdentifierKind.Parameter, "M:System.Collections.Generic.HashSet`1.Add(`0)/item");
            string T = Builder.GetName(IdentifierKind.TypeParameter, "T:System.Collections.Generic.HashSet`1/T");
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(DerivableSetSource, Output, Builder.Prelude, CreateDerivableSetModel("element: E")), out string Messages);

            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);

            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Manifest.MemberClauses.Select(p => p.Id), Is.EqualTo(["M:System.Collections.Generic.HashSet`1.Add(`0)"]));
            Assert.That(Manifest.MemberClauses.SelectMany(p => p.Clauses), Is.EqualTo([$"requires {Item} == {Item}", $"ensures result ==> {Item} in Elements()", $"ensures forall x: {T} :: x in old(Elements()) ==> x in Elements()"]));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    public void TestDerivableModelClausesWithOtherParameters()
    {
        string AddName = Builder.GetName(IdentifierKind.Method, "Add(`0)");
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(DerivableSetSource, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, CreateDerivableSetModel("element: E, other: E")), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith($"error: The declaration of '{AddName}' in 'System.Collections/HashSet.dfy' doesn't have the type parameters, the parameters and the return values that the translation library redeclares" + Environment.NewLine));
    }

    [Test]
    [Category("Builder")]
    public void TestDerivableConstructorClauses()
    {
        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            string Capacity = Builder.GetName(IdentifierKind.Parameter, $"{SetCapacityConstructorId}/capacity");
            string T = Builder.GetName(IdentifierKind.TypeParameter, "T:System.Collections.Generic.HashSet`1/T");
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(DerivableSetSource, Output, Builder.Prelude, CreateDerivableSetModelWithConstructor("capacity: int32", "ensures forall x: E :: x !in Elements()")), out string Messages);

            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);

            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Manifest.MemberClauses.Select(p => p.Id), Is.EqualTo([SetCapacityConstructorId, "M:System.Collections.Generic.HashSet`1.Add(`0)"]));
            Assert.That(Manifest.MemberClauses[0].Clauses, Is.EqualTo([$"requires 0 <= {Capacity}", $"ensures forall x: {T} :: x !in Elements()"]));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    public void TestDerivableConstructorClausesWithOld()
    {
        const string Clause = "ensures Elements() == old(Elements())";

        string ConstructorName = Builder.GetName(IdentifierKind.Constructor, SetCapacityConstructorId);
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(DerivableSetSource, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, CreateDerivableSetModelWithConstructor("capacity: int32", Clause)), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith($"error: The clause '{Clause}' of '{ConstructorName}' in 'System.Collections/HashSet.dfy' uses old, which a constructor of a derivable class cannot use" + Environment.NewLine));
    }

    [Test]
    public void TestDerivableConstructorClausesWithOtherParameters()
    {
        string ConstructorName = Builder.GetName(IdentifierKind.Constructor, SetCapacityConstructorId);
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(DerivableSetSource, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, CreateDerivableSetModelWithConstructor("capacity: int32, other: int32", "ensures Elements() == []")), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith($"error: The declaration of '{ConstructorName}' in 'System.Collections/HashSet.dfy' doesn't have the parameters of the constructor that the translation library redeclares" + Environment.NewLine));
    }

    [Test]
    [Category("Builder")]
    public void TestDeterminism()
    {
        string First = Builder.CreateTemporaryDirectory();
        string Second = Builder.CreateTemporaryDirectory();

        try
        {
            BuilderExitCode FirstCode = Builder.Run(Builder.CreateInputs(Source, First, Builder.Prelude, CreateHashCodeModel()), out _);
            BuilderExitCode SecondCode = Builder.Run(Builder.CreateInputs(Source, Second, Builder.Prelude, CreateHashCodeModel()), out _);
            string Manifest = File.ReadAllText(Path.Combine(First, "CawdFramework.json"));

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That((FirstCode, SecondCode), Is.EqualTo((BuilderExitCode.Success, BuilderExitCode.Success)));
            Assert.That(File.ReadAllBytes(Path.Combine(Second, "CawdFramework.json")), Is.EqualTo(File.ReadAllBytes(Path.Combine(First, "CawdFramework.json"))));
            Assert.That(File.ReadAllBytes(Path.Combine(Second, "CawdFramework.doo")), Is.EqualTo(File.ReadAllBytes(Path.Combine(First, "CawdFramework.doo"))));
            Assert.That(Manifest, Does.StartWith("{\r\n  \"CatalogVersion\": \"1.2.3\",\r\n").And.EndWith("}\r\n"), "The manifest is indented with 2 spaces, with Windows line endings.");
            Assert.That(File.ReadAllBytes(Path.Combine(First, "CawdFramework.json"))[0], Is.EqualTo((byte)'{'), "The manifest has no byte order mark.");
            Assert.That(File.ReadAllBytes(Path.Combine(Second, "CawdFramework-Audit.md")), Is.EqualTo(File.ReadAllBytes(Path.Combine(First, "CawdFramework-Audit.md"))));
            Assert.That(File.ReadAllBytes(Path.Combine(First, "CawdFramework-Audit.md"))[0], Is.EqualTo((byte)'#'), "The audit report has no byte order mark.");
        }
        finally
        {
            Directory.Delete(First, recursive: true);
            Directory.Delete(Second, recursive: true);
        }
    }

    [TestCase("not json", "error: The manifest source is not valid: ")]
    [TestCase("""{"Types":[],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: The framework manifest has no property $.ExternalAssemblies.")]
    [TestCase("""{"ExternalAssemblies":[{"Name":"MpfrDotNet","Versions":["one"]}],"Types":[],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: The value of $.ExternalAssemblies[0].Versions[0] in the framework manifest is not a version.")]
    [TestCase("""{"ExternalAssemblies":[{"Name":"MpfrDotNet","Versions":["1.1.1.18"]},{"Name":"mpfrdotnet","Versions":[]}],"Types":[],"Functions":[],"AcceptedTypes":[]}""", "error: External assembly listed more than once in the manifest source: mpfrdotnet")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[],"Extra":1}""", "error: The manifest source is not valid: The framework manifest has an unknown property $.Extra.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Version","Assembly":"x","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: The framework manifest has an unknown property $.Types[0].Assembly.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Nothing","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: Unknown documentation comment ID in the manifest source: T:System.Nothing")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[{"Id":"M:System.Version.Nothing","ReadsNoState":true}],"AcceptedTypes":[]}""", "error: Unknown documentation comment ID in the manifest source: M:System.Version.Nothing")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Version","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false},{"Id":"T:System.Version","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: Type listed more than once in the manifest source: T:System.Version")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Version","BaseClass":null,"Interfaces":["System.IDisposable"],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: 'System.IDisposable' is not a base of 'T:System.Version' in .NET")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.HashCode","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the type T:System.HashCode is not a class or an interface, and must be modeled.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Version","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":true,"IsDerivable":false,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the type T:System.Version has an Elements function that reads no mutable state, but is not a collection.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.Version","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false,"HasDefault":true}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the type T:System.Version has a default value, but is not a modeled readonly structure.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.IDisposable","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":true,"HasDefault":false},{"Id":"T:System.IO.Stream","BaseClass":null,"Interfaces":["System.IDisposable"],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false,"HasDefault":false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the generated type T:System.IO.Stream declares the modeled base System.IDisposable.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.IDisposable","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":true,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the derivable type T:System.IDisposable is not a class.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:System.IO.Stream","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":false, "HasDefault": false},{"Id":"T:System.IO.FileStream","BaseClass":"System.IO.Stream","Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":true,"IsModeled":false, "HasDefault": false}],"Functions":[],"AcceptedTypes":[]}""", "error: The manifest source is not valid: the base class System.IO.Stream of the derivable type T:System.IO.FileStream is not derivable.")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[{"Id":"T:System.Uri","Reason":"a"},{"Id":"T:System.Uri","Reason":"a"}]}""", "error: Accepted type listed more than once in the manifest source: T:System.Uri")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[{"Id":"T:System.Nothing","Reason":"a"}]}""", "error: Unknown documentation comment ID in the manifest source: T:System.Nothing")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[{"Id":"T:System.InvalidOperationException","Reason":"a"}]}""", "error: Accepted type declared in the framework: T:System.InvalidOperationException")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[{"Id":"T:System.Uri","Reason":" "}]}""", "error: Accepted type without reason in the manifest source: T:System.Uri")]
    [TestCase("""{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[{"Id":"T:System.Uri"}]}""", "error: The manifest source is not valid: The framework manifest has no property $.AcceptedTypes[0].Reason.")]
    public void TestInvalidSource(string source, string expected)
    {
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(source, Path.Combine(Path.GetTempPath(), "unused")), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.StartWith(expected));
    }

    [Test]
    [Category("Builder")]
    public void TestExternalType()
    {
        const string ExternalSource = """
            {
              "ExternalAssemblies": [
                { "Name": "MpfrDotNet", "Versions": [ "1.1.0.17", "1.1.1.18" ] }
              ],
              "Types": [
                { "Id": "T:MpirDotNet.mpz_t", "BaseClass": null, "Interfaces": [], "IsCollection": false, "ElementsReadsNoState": false, "IsDerivable": false, "IsModeled": true, "HasDefault": false }
              ],
              "Functions": [
                { "Id": "M:MpirDotNet.mpz_t.get_Zero", "ReadsNoState": true }
              ],
              "AcceptedTypes": []
            }
            """;

        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            // The members of mpz_t are declared in the newtype with the fixed name integer.
            DafnyModel IntegerModel = new("MpfrDotNet/Integer.dfy", $"newtype integer = int\n{{\n    static function {Builder.GetName(IdentifierKind.Method, "get_Zero")}(): integer\n    {{\n        0\n    }}\n}}\n");
            BuilderInputs Inputs = Builder.CreateInputs(ExternalSource, Output, Builder.Prelude, IntegerModel) with { ExternalAssemblyPaths = [Builder.MpfrDotNetPath] };
            BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);
            using FileStream Stream = File.OpenRead(Path.Combine(Output, "CawdFramework.json"));
            FrameworkManifest Manifest = FrameworkManifestReader.Read(Stream);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);
            Assert.That(Manifest.ExternalAssemblies.Select(p => p.Name), Is.EqualTo(["MpfrDotNet"]));
            Assert.That(Manifest.ExternalAssemblies.SelectMany(p => p.Versions), Is.EqualTo([new Version(1, 1, 0, 17), new Version(1, 1, 1, 18)]));
            Assert.That(Manifest.RuntimeAssemblies, Does.Not.Contain("MpfrDotNet"), "The runtime assemblies are those of the reference pack only.");
            Assert.That(Manifest.Types.Where(p => p.Id == "T:MpirDotNet.mpz_t").Select(p => p.Assembly), Is.EqualTo(["MpfrDotNet"]));
            Assert.That(Manifest.Assemblies.Select(p => p.Name), Has.Member("MpfrDotNet"));
            Assert.That(Manifest.Functions.Select(p => (p.Id, p.HasBody)), Is.EqualTo([("M:MpirDotNet.mpz_t.get_Zero", true)]));
            Assert.That(Manifest.ExcludedMethods, Has.Member("M:MpirDotNet.mpz_t.get_One").And.No.Member("M:MpirDotNet.mpz_t.get_Zero"));
            Assert.That(File.ReadAllText(Path.Combine(Output, "CawdFramework-Audit.md")), Does.Not.Contain("MpirDotNet"), "Only the types of the reference assemblies are audited.");
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    public void TestExternalModelNameNotOfTheType()
    {
        const string ExternalSource = """{"ExternalAssemblies":[{"Name":"MpfrDotNet","Versions":["1.1.1.18"]}],"Types":[{"Id":"T:MpirDotNet.mpq_t","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":true,"HasDefault":false}],"Functions":[],"AcceptedTypes":[]}""";

        DafnyModel RationalModel = new("MpfrDotNet/Rational.dfy", "newtype rational = real\n{\n    static function Helper(): rational { 0.0 }\n}\n");
        BuilderInputs Inputs = Builder.CreateInputs(ExternalSource, Path.Combine(Path.GetTempPath(), "unused"), Builder.Prelude, RationalModel) with { ExternalAssemblyPaths = [Builder.MpfrDotNetPath] };
        BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Does.EndWith("error: 'Helper' in 'MpfrDotNet/Rational.dfy' is not the name of a member of 'T:MpirDotNet.mpq_t'" + Environment.NewLine));
    }

    [TestCase("""{"ExternalAssemblies":[],"Types":[{"Id":"T:MpirDotNet.mpz_t","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":true,"HasDefault":false}],"Functions":[],"AcceptedTypes":[]}""", "error: 'T:MpirDotNet.mpz_t' is in 'MpfrDotNet', which is neither a reference assembly nor an external assembly of the manifest source")]
    [TestCase("""{"ExternalAssemblies":[{"Name":"MpfrDotNet","Versions":["1.1.0.17"]}],"Types":[{"Id":"T:MpirDotNet.mpz_t","BaseClass":null,"Interfaces":[],"IsCollection":false,"ElementsReadsNoState":false,"IsDerivable":false,"IsModeled":true,"HasDefault":false}],"Functions":[],"AcceptedTypes":[]}""", "error: Version 1.1.1.18 of the external assembly 'MpfrDotNet' is not listed in the manifest source")]
    public void TestExternalAssemblyNotListed(string source, string expected)
    {
        BuilderInputs Inputs = Builder.CreateInputs(source, Path.Combine(Path.GetTempPath(), "unused")) with { ExternalAssemblyPaths = [Builder.MpfrDotNetPath] };
        BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.InvalidInput));
        Assert.That(Messages, Is.EqualTo(expected + Environment.NewLine));
    }

    [Test]
    public void TestExternalAssemblyNotFound()
    {
        const string Missing = @"C:\nowhere\MpfrDotNet.dll";

        BuilderInputs Inputs = Builder.CreateInputs(Builder.EmptySource, Path.Combine(Path.GetTempPath(), "unused")) with { ExternalAssemblyPaths = [Missing] };
        BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.EnvironmentError));
        Assert.That(Messages, Is.EqualTo($"error: The external assembly was not found at '{Missing}'{Environment.NewLine}"));
    }

    [Test]
    public void TestReferencesNotFound()
    {
        const string Missing = @"C:\nowhere\ref";

        BuilderInputs Inputs = Builder.CreateInputs(Builder.EmptySource, Path.Combine(Path.GetTempPath(), "unused")) with { ReferenceDirectory = Missing };
        BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.EnvironmentError));
        Assert.That(Messages, Is.EqualTo($"error: The reference assemblies were not found in '{Missing}'{Environment.NewLine}"));
    }

    [Test]
    public void TestDafnyNotFound()
    {
        BuilderInputs Inputs = Builder.CreateInputs(Builder.EmptySource, Path.Combine(Path.GetTempPath(), "unused")) with { DafnyCommand = "no-such-dafny-command" };
        BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.EnvironmentError));
        Assert.That(Messages, Does.EndWith(Environment.NewLine).And.Contain("error: Dafny cannot be run: "));
    }

    [Test]
    public void TestWrongDafnyVersion()
    {
        string Directory = Builder.CreateTemporaryDirectory();

        try
        {
            string Command = Path.Combine(Directory, "dafny.cmd");
            File.WriteAllText(Command, "@echo 4.10.0\r\n");

            BuilderInputs Inputs = Builder.CreateInputs(Builder.EmptySource, Path.Combine(Directory, "output")) with { DafnyCommand = Command };
            BuilderExitCode ExitCode = Builder.Run(Inputs, out string Messages);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.EnvironmentError));
            Assert.That(Messages, Does.EndWith($"error: Dafny 4.11 is required, found 4.10.0{Environment.NewLine}"));
        }
        finally
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    [Test]
    [Category("Builder")]
    public void TestDafnyErrors()
    {
        BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Builder.EmptySource, Path.Combine(Path.GetTempPath(), "unused"), new DafnyModel("Bad.dfy", "method {")), out string Messages);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.DafnyError));
        Assert.That(Messages, Does.EndWith($"error: Dafny reported errors when building the framework{Environment.NewLine}"));
    }

    [Test]
    [Category("Builder")]
    public void TestModelPathWithSpace()
    {
        const string Model = "function Helper(): int32 { 0 }\n";

        string Output = Builder.CreateTemporaryDirectory();

        try
        {
            // Dafny receives its arguments in a response file, where a path with a space must be quoted.
            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Builder.EmptySource, Output, Builder.Prelude, new DafnyModel("My Models/Helper.dfy", Model)), out string Messages);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.Success), Messages);
            Assert.That(new FileInfo(Path.Combine(Output, "CawdFramework.doo")).Length, Is.GreaterThan(0));
        }
        finally
        {
            Directory.Delete(Output, recursive: true);
        }
    }

    [Test]
    [Category("Builder")]
    public void TestCopyFailure()
    {
        string Directory = Builder.CreateTemporaryDirectory();

        try
        {
            // A file where the output directory should be makes the copy fail.
            string Output = Path.Combine(Directory, "output");
            File.WriteAllText(Output, string.Empty);

            BuilderExitCode ExitCode = Builder.Run(Builder.CreateInputs(Builder.EmptySource, Output), out string Messages);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo(BuilderExitCode.EnvironmentError));
            Assert.That(Messages, Does.Contain($"error: The files cannot be copied to '{Output}': "));
        }
        finally
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    [Test]
    [NonParallelizable]
    public void TestUsage()
    {
        TextWriter Previous = Console.Error;
        using StringWriter Error = new();

        Console.SetError(Error);

        try
        {
            int ExitCode = Program.Main([]);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(ExitCode, Is.EqualTo((int)BuilderExitCode.InvalidInput));
            Assert.That(Error.ToString(), Is.EqualTo($"error: Usage: CawdFrameworkBuilder <solution directory>{Environment.NewLine}"));
        }
        finally
        {
            Console.SetError(Previous);
        }
    }

    [Test]
    [Category("Builder")]
    public void TestMain()
    {
        string Solution = Builder.CreateTemporaryDirectory();
        TextWriter Previous = Console.Error;
        using StringWriter Error = new();

        Console.SetError(Error);

        try
        {
            int ExitCode = Program.Main([Solution]);

            // The builder reads its embedded resources, the manifest source and the Dafny models, and the reference assemblies, and runs Dafny.
            Assert.That(ExitCode, Is.EqualTo((int)BuilderExitCode.Success), Error.ToString());
        }
        finally
        {
            Console.SetError(Previous);
            Directory.Delete(Solution, recursive: true);
        }
    }

    [Test]
    [NonParallelizable]
    public void TestReferenceDirectory()
    {
        const string PackageRoot = @"C:\packages";

        string? Previous = Environment.GetEnvironmentVariable("NUGET_PACKAGES");

        try
        {
            Environment.SetEnvironmentVariable("NUGET_PACKAGES", PackageRoot);
            string Configured = Program.GetReferenceDirectory("1.2.3");

            Environment.SetEnvironmentVariable("NUGET_PACKAGES", null);
            string Default = Program.GetReferenceDirectory("1.2.3");

            Environment.SetEnvironmentVariable("NUGET_PACKAGES", PackageRoot);
            string MpfrDotNet = Program.GetMpfrDotNetPath("1.2.3");

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Configured, Is.EqualTo(Path.Combine(PackageRoot, "microsoft.netcore.app.ref", "1.2.3", "ref", "net10.0")));
            Assert.That(MpfrDotNet, Is.EqualTo(Path.Combine(PackageRoot, "dlebansais.mpfrdotnet", "1.2.3", "lib", "netstandard2.0", "MpfrDotNet.dll")));
            Assert.That(Default, Is.EqualTo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "microsoft.netcore.app.ref", "1.2.3", "ref", "net10.0")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("NUGET_PACKAGES", Previous);
        }
    }

    private static DafnyModel CreateHashCodeModel()
        => new("System.Runtime/HashCode.dfy", $"datatype {Builder.GetName(IdentifierKind.Datatype, "T:System.HashCode")} = HashCode()\n{{\n    static method {Builder.GetName(IdentifierKind.Method, "Combine``2(``0,``1)")}<T1, T2>(value1: T1, value2: T2) returns (result: int32)\n}}\n");

    // A model of HashSet<T> as a derivable class, whose Add method has clauses that use names of the model: E for the type parameter of the trait, added for
    // the return value, and the given parameters.
    private static DafnyModel CreateDerivableSetModel(string parameters)
    {
        string SetName = Builder.GetName(IdentifierKind.Trait, "T:System.Collections.Generic.HashSet`1");
        string AddName = Builder.GetName(IdentifierKind.Method, "Add(`0)");
        string Model = $"type BoundedSeq<T> = s: seq<T> | |s| < 0x8000_0000 witness []\ntrait {SetName}<E> extends object\n{{\n    function Elements(): BoundedSeq<E>\n        reads this\n\n    // Add(`0).\n    method {AddName}({parameters}) returns (added: bool)\n        modifies (iset o: object {{:nowarn}} | true)\n        requires element == element\n        ensures added ==>\n            element in Elements()\n        ensures forall x: E :: x in old(Elements()) ==> x in Elements()\n}}\n";

        return new DafnyModel("System.Collections/HashSet.dfy", Model);
    }

    // The model of a derivable HashSet<T> whose class declares the constructor HashSet(int) with the given parameters, and the clause requires 0 <= capacity
    // followed by the given clause.
    private static DafnyModel CreateDerivableSetModelWithConstructor(string parameters, string clause)
    {
        string SetName = Builder.GetName(IdentifierKind.Trait, "T:System.Collections.Generic.HashSet`1");
        string ClassName = Builder.GetName(IdentifierKind.Class, "T:System.Collections.Generic.HashSet`1");
        string ConstructorName = Builder.GetName(IdentifierKind.Constructor, SetCapacityConstructorId);
        string AddName = Builder.GetName(IdentifierKind.Method, "Add(`0)");
        string AddDeclaration = $"method {AddName}(element: E) returns (added: bool)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures forall x: E :: x in old(Elements()) ==> x in Elements()\n";
        string Model = $"type BoundedSeq<T> = s: seq<T> | |s| < 0x8000_0000 witness []\ntrait {SetName}<E> extends object\n{{\n    function Elements(): BoundedSeq<E>\n        reads this\n\n    {AddDeclaration}}}\n\nclass {ClassName}<E> extends {SetName}<E>\n{{\n    constructor {{:axiom}} {ConstructorName}({parameters})\n        requires 0 <= capacity\n        {clause}\n\n    function {{:axiom}} Elements(): BoundedSeq<E>\n        reads this\n\n    {AddDeclaration.Replace("method ", "method {:axiom} ", StringComparison.Ordinal)}}}\n";

        return new DafnyModel("System.Collections/HashSet.dfy", Model);
    }
}
