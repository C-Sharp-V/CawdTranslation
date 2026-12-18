namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ArrayTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],My.Access,My.Color,System.Byte,System.String,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestArrays()
    {
        const string Body = "int n = values.Length; int first = values[0]; values[1] = first; values[n - 1] += 2; int[] made = new int[3]; int[] init = new int[] { 1, 2 }; int[] coll = [1, 2]; int[] empty = []; int[] spread = [.. values, 4, .. list];";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {n}: int32 := ArrayLength({values});",
            "var {first}: int32 := {values}[0];",
            "{values}[1] := {first};",
            "var h_1: int32 := ({n} - 1);",
            "{values}[h_1] := {values}[h_1] + (2);",
            "var {made}: array<int32> := new int32[3];",
            "var {init}: array<int32> := new int32[2][1, 2];",
            "var {coll}: array<int32> := new int32[2][1, 2];",
            "var {empty}: array<int32> := new int32[0];",
            "var h_2: seq<int32> := {values}[..] + [4] + {list}.Elements();",
            "var {spread}: array<int32> := new int32[|h_2|](i requires 0 <= i < |h_2| => h_2[i]);")));
    }

    [Test]
    public void TestEnumsAndBitwiseAssignments()
    {
        const string Body = "Access access = a; Color color = c; byte bb = b; string ss = s; Access both = access | Access.Write; bool can = access.HasFlag(Access.Read); access &= Access.Read; access = ~access; color++; color += 1; bb |= 1; bb <<= 2; ss += \"x\";";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {access}: {Access} := {a};",
            "var {color}: {Color} := {c};",
            "var {bb}: uint8 := {b};",
            "var {ss}: {String} := {s};",
            "var {both}: {Access} := (BitOr_uint8({access} as uint8, 2 as uint8) as {Access});",
            "var {can}: bool := (BitAnd_uint8({access} as uint8, 1 as uint8) == (1 as uint8));",
            "{access} := (BitAnd_uint8({access} as uint8, 1 as uint8) as {Access});",
            "{access} := (BitNot_uint8({access} as uint8) as {Access});",
            "{color} := {color} + 1;",
            "{color} := ({color} + 1);",
            "{bb} := (BitOr_int32(({bb} as int32), 1) as uint8);",
            "{bb} := (ShiftLeft_int32(({bb} as int32), 2) as uint8);",
            "{ss} := {String}.{Concat}({ss}, StringLiteral([120]));")));
    }

    [TestCase("Color x = c | Color.Green;", UnsupportedCode.BitwiseOperator, "The operator of c | Color.Green is applied to the enum My.Color, which doesn't have the Flags attribute.")]
    [TestCase("Color x = c; x &= Color.Green;", UnsupportedCode.BitwiseOperator, "The operator of x &= Color.Green is applied to the enum My.Color, which doesn't have the Flags attribute.")]
    [TestCase("Color x = ~c;", UnsupportedCode.BitwiseOperator, "The operator of ~c is applied to a type that is not an integer type or an enum with the Flags attribute.")]
    [TestCase("bool x = a.HasFlag(c);", UnsupportedCode.BitwiseOperator, "HasFlag in a.HasFlag(c) is not called on an enum with the Flags attribute, with an argument of the same type.")]
    [TestCase("IShape? other = null; Shape? x = (Shape?)other;", UnsupportedCode.UnsupportedCast, "The cast (Shape?)other is not between integer types, char and enums.")]
    [TestCase("IShape? other = null; Shape? x = other as Shape;", UnsupportedCode.AsOperator, "The types of the as operator in other as Shape are not related.")]
    [TestCase("System.Collections.Generic.IList<int> x = values;", UnsupportedCode.ArrayConversion, "The array values is converted to System.Collections.Generic.IList<int>.")]
    [TestCase("string[] y = []; System.IComparable[] x = y;", UnsupportedCode.VarianceConversion, "The array y is converted to System.IComparable[], which relies on array covariance.")]
    [TestCase("int x = values.Rank;", UnsupportedCode.UnsupportedArrayMember, "The member Rank of an array is not supported.")]
    [TestCase("object x = values.Clone();", UnsupportedCode.UnsupportedArrayMember, "The member Clone of an array is not supported.")]
    [TestCase("int[,] x = new int[2, 2];", UnsupportedCode.MultidimensionalArray, "The multidimensional array creation new int[2, 2] is not supported.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [Test]
    public void TestTypeParameterArrayCreation()
    {
        const string Source = "namespace My { public class Shape { /// <nothrow/>\n public T[] Make<T>() => new T[1]; } }";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.TypeParameterArrayCreation)}: The array creation new T[1] has a type parameter as its element type."));
    }

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{Access}"] = Names.Get(IdentifierKind.Enum, "T:My.Access"),
            ["{Color}"] = Names.Get(IdentifierKind.Enum, "T:My.Color"),
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{Concat}"] = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)"),
            ["{values}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/values"),
            ["{list}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/list"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
            ["{b}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/b"),
            ["{c}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/c"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "n", "first", "made", "init", "coll", "empty", "spread", "access", "color", "bb", "ss", "both", "can" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = Translate(Source(body));

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static string Source(string body)
        => $$"""
            #nullable enable
            namespace My
            {
                [System.Flags] public enum Access : byte { None = 0, Read = 1, Write = 2 }
                public enum Color { Red, Green }
                public interface IShape { }
                public class Shape
                {
                    /// <nothrow/>
                    public void Run(int[] values, Access a, Color c, byte b, string s, System.Collections.Generic.List<int> list)
                    {
                        {{body}}
                    }
                }
            }
            """;

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
