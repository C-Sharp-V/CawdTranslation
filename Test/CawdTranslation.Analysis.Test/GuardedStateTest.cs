namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class GuardedStateTest
{
    [TestCase("public class C { private int M; }", true)]
    [TestCase("public class C { internal int M; }", true)]
    [TestCase("public class C { private protected int M; }", true)]
    [TestCase("public class C { public int M; }", false)]
    [TestCase("internal class C { public int M; }", true)]
    [TestCase("public class C { private readonly int M; }", false)]
    [TestCase("public class C { private static int M; }", false)]
    [TestCase("public class C { private const int M = 1; }", false)]
    [TestCase("public struct C { private int M; }", false)]
    [TestCase("public class C { public int M { get; private set; } }", true)]
    [TestCase("public class C { public int M { get; internal set; } }", true)]
    [TestCase("public class C { public int M { get; set; } }", false)]
    [TestCase("public class C { public int M { get; init; } }", false)]
    [TestCase("public class C { public int M { get; } }", false)]
    [TestCase("public class C { private int M { get => 0; set { } } }", false)]
    [TestCase("public class C { public virtual int M { get; internal set; } }", false)]
    [TestCase("public class B { public virtual int M { get; internal set; } } public class C : B { public override int M { get; internal set; } }", false)]
    [TestCase("public class C { public int M { get; protected set; } }", false)]
    [TestCase("public sealed class C { public int M { get; protected set; } }", true)]
    [TestCase("public class C { internal C() { } public int M { get; protected set; } }", true)]
    [TestCase("public class C { internal C() { } public int M { get; protected internal set; } }", true)]
    [TestCase("public class C { internal C() { } public int M { get; protected set; } } public class D : C { }", false)]
    [TestCase("public class C { internal C() { } public int M { get; protected set; } } public sealed class D : C { }", true)]
    [TestCase("public interface I { int M { get; set; } } internal class C : I { public int M { get; set; } }", false)]
    [TestCase("public interface I { int M { get; } } internal class C : I { public int M { get; set; } }", true)]
    [TestCase("public interface I { int M { get; set; } } internal class C { public int M { get; set; } } internal class D : C, I { }", false)]
    [TestCase("public class O { private class C { public int M; } }", true)]
    public void TestIsGuarded(string source, bool expected)
        => Assert.That(IsGuarded(source), Is.EqualTo(expected));

    [TestCase("Product.Test", "internal", true)]
    [TestCase("Product.tests", "internal", true)]
    [TestCase("Product.UnitTests, PublicKey=0024", "internal", true)]
    [TestCase("Product.IntegrationTests", "internal", true)]
    [TestCase("Product.Tools", "internal", false)]
    [TestCase("ProductTest", "internal", false)]
    [TestCase("Product.Tools", "private protected", false)]
    [TestCase("Product.Tools", "private", true)]
    public void TestFriendAssembly(string friendName, string accessibility, bool expected)
        => Assert.That(IsGuarded($$"""[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{{friendName}}")] public class C { {{accessibility}} int M; }"""), Is.EqualTo(expected));

    private static bool IsGuarded(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetSymbolsWithName("C", SymbolFilter.Type).OfType<INamedTypeSymbol>().Single();

        return GuardedState.IsGuarded(Type.GetMembers("M").Single());
    }
}
