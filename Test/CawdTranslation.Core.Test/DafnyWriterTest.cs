namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal class DafnyWriterTest
{
    private const string FilePath = "Foo.cs";
    private const string FileName = "c_985e960edf4f891a.dfy";

    [Test]
    public void TestLayout()
    {
        Counterpart First = new(FilePath, new TextSpan(0, 5), IsApproximate: false);
        Counterpart Second = new(FilePath, new TextSpan(6, 3), IsApproximate: false);
        DafnyWriter Writer = new();

        Writer.Write("class", First);
        Writer.WriteSpace();
        Writer.Write("C", Second);
        Writer.WriteLine();
        Writer.Indent();
        Writer.Write("{", First);
        Writer.WriteLine();
        Writer.Unindent();
        Writer.Write("}", Second);
        DafnyFile File = Writer.ToFile(FileName);
        TextSpan[] ExpectedDafnySpans = [new(0, 5), new(6, 1), new(12, 1), new(14, 1)];
        TextSpan[] ExpectedCSharpSpans = [First.Span, Second.Span, First.Span, Second.Span];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Name, Is.EqualTo(FileName));
        Assert.That(File.Content, Is.EqualTo("class C\n    {\n}"));
        Assert.That(File.TokenMap.Select(p => p.DafnySpan), Is.EqualTo(ExpectedDafnySpans));
        Assert.That(File.TokenMap.Select(p => p.CSharpSpan), Is.EqualTo(ExpectedCSharpSpans));
        Assert.That(File.TokenMap.Select(p => p.CSharpFilePath), Is.All.EqualTo(FilePath));
    }

    [Test]
    public void TestApproximateCounterparts()
    {
        const string OtherPath = "Bar.cs";

        Counterpart First = new(FilePath, new TextSpan(10, 5), IsApproximate: false);
        Counterpart Last = new(OtherPath, new TextSpan(20, 4), IsApproximate: false);
        DafnyWriter Writer = new();

        Writer.Write("{", Counterpart.Approximate);
        Writer.Write("a", First);
        Writer.Write("(", Counterpart.Approximate);
        Writer.Write(")", Counterpart.Approximate);
        Writer.Write("b", Last);
        Writer.Write(";", Counterpart.Approximate);
        ImmutableArray<TokenMapping> TokenMap = Writer.ToFile(FileName).TokenMap;
        string[] ExpectedPaths = [FilePath, FilePath, OtherPath, OtherPath, OtherPath, OtherPath];
        TextSpan[] ExpectedSpans = [new(10, 0), First.Span, new(20, 0), new(20, 0), Last.Span, new(24, 0)];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TokenMap.Select(p => p.CSharpFilePath), Is.EqualTo(ExpectedPaths));
        Assert.That(TokenMap.Select(p => p.CSharpSpan), Is.EqualTo(ExpectedSpans));
    }

    [Test]
    public void TestOnlyApproximateCounterparts()
    {
        DafnyWriter Writer = new();

        Writer.Write("{", Counterpart.Approximate);
        Writer.Write("}", Counterpart.Approximate);
        ImmutableArray<TokenMapping> TokenMap = Writer.ToFile(FileName).TokenMap;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TokenMap.Select(p => p.CSharpFilePath), Is.All.Empty);
        Assert.That(TokenMap.Select(p => p.CSharpSpan), Is.All.Default);
    }

    [Test]
    public void TestCounterpartOfSyntax()
    {
        const string Source = "class Foo { }";

        SyntaxTree Tree = CSharpSyntaxTree.ParseText(Source, path: FilePath);
        ClassDeclarationSyntax Declaration = Tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();

        Counterpart OfNode = Counterpart.Of(Declaration);
        Counterpart OfToken = Counterpart.Of(Declaration.Identifier);
        Counterpart OfDetachedToken = Counterpart.Of(SyntaxFactory.Identifier("Bar"));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(OfNode, Is.EqualTo(new Counterpart(FilePath, new TextSpan(0, 13), IsApproximate: false)));
        Assert.That(OfToken, Is.EqualTo(new Counterpart(FilePath, new TextSpan(6, 3), IsApproximate: false)));
        Assert.That(OfDetachedToken.FilePath, Is.Empty);
    }
}
