namespace CSharpV.Cawd.Translation.Expressions.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class BodyTextTest
{
    private const string Source = """
        namespace My
        {
            public class Foo
            {
                public static int Shared { get; set; }
                public int Own { get; set; }
                public void Test<TA, TB>() { }
            }
        }
        """;

    private readonly INamedTypeSymbol Foo = Sample.CreateCompilation(source: Source).GetTypeByMetadataName("My.Foo") ?? throw new InvalidOperationException("The type is not found.");

    [Test]
    public void TestSeparator()
    {
        DafnyWriter Writer = new();
        bool IsFirst = true;

        BodyText.WriteSeparator(Writer, ref IsFirst);
        bool IsEmptyAfterFirst = Writer.IsEmpty;
        bool IsFirstAfterFirst = IsFirst;
        BodyText.WriteSeparator(Writer, ref IsFirst);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsEmptyAfterFirst, Is.True);
        Assert.That(IsFirstAfterFirst, Is.False);
        Assert.That(Writer.Text, Is.EqualTo("\n"));
        Assert.That(IsFirst, Is.False);
    }

    [Test]
    public void TestFrameAndBlock()
    {
        BodyContext Context = CreateContext();
        DafnyWriter Writer = Context.Writer;

        BodyText.WriteFrame(Writer, Counterpart.Approximate);
        BodyText.WriteInBlock(Context, Counterpart.Approximate, () => BodyText.EndStatement(Writer, Counterpart.Approximate));
        Writer.Write("end", Counterpart.Approximate);

        Assert.That(Writer.Text, Is.EqualTo("    modifies (iset o: object {:nowarn} | true)\n{\n    ;\n}\nend"));
    }

    // The first copy of the statements of a loop condition declares the variable in its own block, where the second copy cannot assign it.
    [Test]
    public void TestTemporaryInBlock()
    {
        BodyContext Context = CreateContext();

        Context.IsReassigning = true;
        BodyText.WriteInBlock(Context, Counterpart.Approximate, () => BodyText.WriteTemporary(Context, "h_1", p => p.Write("int", Counterpart.Approximate), value: null, Counterpart.Approximate));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Context.Writer.Text, Is.EqualTo("{\n    var h_1: int;\n}\n"));
        Assert.That(Context.IsReassigning, Is.True);
    }

    [TestCase(false, true, "var h_1: int := 5;\n")]
    [TestCase(false, false, "var h_1: int;\n")]
    [TestCase(true, true, "h_1 := 5;\n")]
    [TestCase(true, false, "")]
    public void TestTemporary(bool isReassigning, bool hasValue, string expected)
    {
        BodyContext Context = CreateContext();
        DafnyWriter Value = new();

        Context.IsReassigning = isReassigning;
        Value.Write("5", Counterpart.Approximate);
        BodyText.WriteTemporary(Context, "h_1", p => p.Write("int", Counterpart.Approximate), hasValue ? Value : null, Counterpart.Approximate);

        Assert.That(Context.Writer.Text, Is.EqualTo(expected));
    }

    [TestCase(false, "assert false;\n")]
    [TestCase(true, "return Thrown(x);\n")]
    public void TestExceptionExitOfMethod(bool isThrowing, string expected)
    {
        BodyContext Context = CreateContext(isThrowing);

        BodyText.WriteExceptionExit(Context, "x", Counterpart.Approximate);

        Assert.That(Context.Writer.Text, Is.EqualTo(expected));
    }

    [TestCase(false, "e_2 := x; break l_2;\n")]
    [TestCase(true, "e_2 := x; break d_2;\n")]
    public void TestExceptionExitOfTry(bool isCatch, string expected)
    {
        BodyContext Context = CreateContext(isThrowing: true);

        Context.TryRegionStack.Push(new TryRegion(1, IsCatch: !isCatch, HasFinally: false, JumpDepth: 0));
        Context.TryRegionStack.Push(new TryRegion(2, isCatch, HasFinally: false, JumpDepth: 0));
        BodyText.WriteExceptionExit(Context, "x", Counterpart.Approximate);

        Assert.That(Context.Writer.Text, Is.EqualTo(expected));
    }

    [TestCase(false, false, "return;\n")]
    [TestCase(true, false, "w_1 := true; break l_1;\n")]
    [TestCase(true, true, "w_1 := true; break d_1;\n")]
    public void TestReturnExit(bool hasFinally, bool isCatch, string expected)
    {
        BodyContext Context = CreateContext();

        Context.TryRegionStack.Push(new TryRegion(1, isCatch, hasFinally, JumpDepth: 0));
        Context.TryRegionStack.Push(new TryRegion(2, IsCatch: false, HasFinally: false, JumpDepth: 0));
        BodyText.WriteReturnExit(Context, Counterpart.Approximate, Counterpart.Approximate);

        Assert.That(Context.Writer.Text, Is.EqualTo(expected));
    }

    [Test]
    public void TestJumpTargetBody()
    {
        BodyContext Context = CreateContext();
        JumpTarget Target = new(JumpTargetKind.Loop, 1, HasHoistedCondition: false);
        JumpTarget[] TargetList = [];

        BodyText.WriteJumpTargetBody(Context, Target, () => TargetList = [.. Context.JumpTargetStack]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TargetList, Is.EqualTo([Target]));
        Assert.That(Context.JumpTargetStack, Is.Empty);
        Assert.That(() => BodyText.WriteJumpTargetBody(Context, Target, () => throw new NotSupportedException()), Throws.TypeOf<NotSupportedException>());
        Assert.That(Context.JumpTargetStack, Is.Empty);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void TestJumpOutOfFinally(int targetIndex)
    {
        BodyContext Context = CreateJumpContext(hasFinally: true, targetIndex, out JumpTarget Target);

        UnsupportedException? Exception = Assert.Throws<UnsupportedException>(() => BodyText.CheckJumpOutOfFinally(Context, Target, SyntaxFactory.ParseStatement("break;")));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Exception?.Feature.Code, Is.EqualTo(UnsupportedCode.JumpOutOfFinally));
        Assert.That(Exception?.Feature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.JumpOutOfFinally)}: The statement break; leaves a try statement that has a finally block."));
    }

    [TestCase(true, 2)]
    [TestCase(false, 0)]
    public void TestJumpNotOutOfFinally(bool hasFinally, int targetIndex)
    {
        BodyContext Context = CreateJumpContext(hasFinally, targetIndex, out JumpTarget Target);

        Assert.That(() => BodyText.CheckJumpOutOfFinally(Context, Target, SyntaxFactory.ParseStatement("break;")), Throws.Nothing);
    }

    [TestCase("Shared", "static ")]
    [TestCase("Own", "")]
    public void TestStaticModifier(string propertyName, string expected)
    {
        DafnyWriter Writer = new();
        IMethodSymbol Accessor = Foo.GetMembers($"get_{propertyName}").OfType<IMethodSymbol>().Single();

        BodyText.WriteStaticModifier(Writer, Accessor, Counterpart.Approximate);

        Assert.That(Writer.Text, Is.EqualTo(expected));
    }

    [TestCase(true, "f_1, f_2")]
    [TestCase(false, ", f_1, f_2")]
    public void TestNullableForms(bool isFirst, string expected)
    {
        DafnyWriter Writer = new();
        IMethodSymbol Method = GetMethod();
        List<NullableForm> FormList = [new(Method.TypeParameters[0], "f_1"), new(Method.TypeParameters[1], "f_2")];

        BodyText.WriteNullableForms(Writer, FormList, Counterpart.Approximate, isFirst);

        Assert.That(Writer.Text, Is.EqualTo(expected));
    }

    private IMethodSymbol GetMethod()
        => Foo.GetMembers("Test").OfType<IMethodSymbol>().Single();

    // Two loops that contain a try statement, whose body contains a third loop.
    private BodyContext CreateJumpContext(bool hasFinally, int targetIndex, out JumpTarget target)
    {
        JumpTarget[] TargetList = [new(JumpTargetKind.Loop, 1, HasHoistedCondition: false), new(JumpTargetKind.Loop, 2, HasHoistedCondition: false), new(JumpTargetKind.Loop, 3, HasHoistedCondition: false)];
        BodyContext Context = CreateContext();

        foreach (JumpTarget Item in TargetList)
            Context.JumpTargetStack.Push(Item);

        Context.TryRegionStack.Push(new TryRegion(1, IsCatch: false, hasFinally, JumpDepth: 2));
        target = TargetList[targetIndex];
        return Context;
    }

    private BodyContext CreateContext(bool isThrowing = false)
        => new(new DafnyWriter(), GetMethod(), isThrowing, []);
}
