namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class FirstPhaseGuardTest
{
    private const string ConstructorId = "M:My.Item.#ctor(System.Int32,System.Int32,My.Item,My.Item)";

    [Test]
    public void TestGuardsInFirstPhase()
    {
        const string Members = """
            public Item(int size, int count, Item? next, Item last)
            {
                System.ArgumentOutOfRangeException.ThrowIfNegative(size);
                Size = size;
                Other = 1;

                if (count < size)
                    throw new System.ArgumentOutOfRangeException(nameof(Count));

                if (last is null)
                {
                    throw new System.ArgumentNullException(nameof(last));
                }

                Count = count;
                System.ArgumentNullException.ThrowIfNull(next);
                Other = 2;
            }
            """;

        string Size = Parameter("size");
        string Count = Parameter("count");
        string Next = Parameter("next");
        string Last = Parameter("last");
        string SizeField = Field("Size");
        string CountField = Field("Count");
        string OtherField = Field("Other");
        string Body = Names.Get(IdentifierKind.ConstructorBody, ConstructorId);
        string Content = Translate(Members);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Lines(
            $"        {OtherField} := 0;",
            $"        assert ({Size} >= 0);",
            $"        {SizeField} := {Size};",
            $"        if ({Count} < {Size})",
            "        {",
            "            assert false;",
            "        }",
            $"        {CountField} := {Count};",
            $"        assert ({Next} != null);",
            "        new;",
            $"        this.{Body}({Size}, {Count}, {Next}, {Last});")));
        Assert.That(Content, Does.Contain(Lines(
            "    {",
            $"        {OtherField} := 1;",
            $"        {OtherField} := 2;",
            "    }")));
    }

    [TestCase("System.ArgumentOutOfRangeException.ThrowIfNegative(Other);")]
    [TestCase("if (size < Other) throw new System.ArgumentOutOfRangeException(nameof(size));")]
    [TestCase("if (size < 0) throw new System.ArgumentOutOfRangeException(Message);")]
    [TestCase("if (size < 0) throw new System.ArgumentOutOfRangeException(nameof(size)); else Other = 1;")]
    [TestCase("if (size < 0) { Other = 1; throw new System.ArgumentOutOfRangeException(nameof(size)); }")]
    public void TestStatementsThatEndTheFirstPhase(string statement)
    {
        string Members = $$"""
            private string Message = "size";

            public Item(int size, int count, Item? next, Item last)
            {
                {{statement}}
                Size = size;
                Count = count;
            }
            """;

        Assert.That(TranslateResult(Members).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.ReadonlyFieldAssignment)}: The readonly field Size is assigned outside the first phase of a constructor."));
    }

    private static string Parameter(string name)
        => Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/{name}");

    private static string Field(string name)
        => Names.Get(IdentifierKind.Field, $"F:My.Item.{name}");

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"{p}\n"));

    private static string Translate(string members)
    {
        TranslationResult Result = TranslateResult(members);

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Item")}.dfy").Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static TranslationResult TranslateResult(string members)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                public class Item
                {
                    private readonly int Size;
                    private readonly int Count;
                    private int Other;

                    {{members}}
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Item") ?? throw new AssertionException("No type My.Item.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
