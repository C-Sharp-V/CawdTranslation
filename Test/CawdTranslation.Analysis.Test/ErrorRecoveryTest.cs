namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ErrorRecoveryTest
{
    [Test]
    public void TestRecoverStatement()
    {
        const string Source = "public class Holder { public void Run() { } }";
        const string Detail = "The statement is abandoned.";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        IMethodSymbol Run = Compilation.GetTypeByMetadataName("Holder")?.GetMembers("Run").OfType<IMethodSymbol>().Single() ?? throw new AssertionException("The method Run is not found.");
        BodyContext Context = new(new DafnyWriter(), Run, isThrowing: false, []);
        ErrorRecovery Recovery = new();
        JumpTarget Outer = new(JumpTargetKind.Loop, Number: 0, HasHoistedCondition: false);
        TryRegion OuterRegion = new(Number: 1, IsCatch: false, HasFinally: false, JumpDepth: 1);

        Context.JumpTargetStack.Push(Outer);
        Context.TryRegionStack.Push(OuterRegion);

        Recovery.RecoverStatement(Context, () =>
        {
            Context.JumpTargetStack.Push(new JumpTarget(JumpTargetKind.Loop, Number: 0, HasHoistedCondition: true));
            Context.TryRegionStack.Push(new TryRegion(Number: 2, IsCatch: true, HasFinally: true, JumpDepth: 2));
            Context.IsReassigning = true;

            throw UnsupportedException.Create(UnsupportedCode.LocalFunctionCapture, Detail, Location.None);
        });

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Context.JumpTargetStack, Is.EqualTo([Outer]), "The jump targets of the abandoned statement are removed.");
        Assert.That(Context.TryRegionStack, Is.EqualTo([OuterRegion]), "The try regions of the abandoned statement are removed.");
        Assert.That(Context.IsReassigning, Is.False, "The state of the context is restored.");
        Assert.That(Recovery.GetUnsupportedFeatures().Select(p => p.Message), Is.EqualTo([$"CAWD2017: {Detail}"]));
    }
}
