namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class ContractConditionsTest
{
    [TestCase("/// <precondition condition=\"int.TryParse(s, out int v)\" cref=\"System.ArgumentException\"/>\npublic void Bad(string s) { }", "CAWD6001: The condition int.TryParse(s, out int v) of the precondition tag of My.Account.Bad(string) is not valid.", TestName = "An out argument.")]
    [TestCase("/// <precondition condition=\"(Count = 1) &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The condition (Count = 1) > 0 of the precondition tag of My.Account.Bad() is not valid.", TestName = "An assignment.")]
    [TestCase("/// <precondition condition=\"(Items ?? throw new System.Exception()).Length &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The condition (Items ?? throw new System.Exception()).Length > 0 of the precondition tag of My.Account.Bad() is not valid.", TestName = "A throw expression.")]
    [TestCase("/// <precondition condition=\"Swap(ref Count)\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }\npublic static bool Swap(ref int x) => true;", "CAWD6001: The condition Swap(ref Count) of the precondition tag of My.Account.Bad() is not valid.", TestName = "A ref argument.")]
    [TestCase("/// <precondition condition=\"other.Hidden &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Bad(Account other) { }\nprotected int Hidden;", "CAWD6001: The condition other.Hidden > 0 of the precondition tag of My.Account.Bad(My.Account) is not valid.", TestName = "A protected member of another instance.")]
    [TestCase("/// <precondition condition=\"other.Check() &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Bad(Account other) { }\nprotected int Check() => 1;", "CAWD6001: The condition other.Check() > 0 of the precondition tag of My.Account.Bad(My.Account) is not valid.", TestName = "A protected method of another instance.")]
    [TestCase("/// <postcondition condition=\"(from result in Items select result).Any()\"/>\npublic void Bad() { }", "CAWD6001: The condition (from result in Items select result).Any() of the postcondition tag of My.Account.Bad() is not valid.", TestName = "A range variable named result.")]
    [TestCase("/// <precondition condition=\"o is System.Collections.Generic.List&lt;Hidden&gt;\" cref=\"System.ArgumentException\"/>\npublic void Bad(object o) { }\nprivate class Hidden { }", "CAWD6001: The condition o is System.Collections.Generic.List<Hidden> of the precondition tag of My.Account.Bad(object) is not valid.", TestName = "A type argument less accessible than the member.")]
    [TestCase("/// <precondition condition=\"--Count &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The condition --Count > 0 of the precondition tag of My.Account.Bad() is not valid.", TestName = "A decrement.")]
    [TestCase("/// <precondition condition=\"Count-- &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The condition Count-- > 0 of the precondition tag of My.Account.Bad() is not valid.", TestName = "A postfix decrement.")]
    [TestCase("/// <precondition x:condition=\"Count &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The precondition tag of My.Account.Bad() has the attribute x:condition, which is not valid.", TestName = "An attribute with a prefix.")]
    [TestCase("/// <precondition condition=\"value &gt; 0\" accessor=\"get\" cref=\"System.ArgumentException\"/>\npublic int Bad { set { } }", "CAWD6001: The accessor attribute of the precondition tag of My.Account.Bad.set is not valid.", TestName = "A get accessor attribute on a property without get accessor.")]
    [TestCase("/// <precondition condition=\"Count &gt; 0\" accessor=\"set\" cref=\"System.ArgumentException\"/>\npublic int Bad => 0;", "CAWD6001: The accessor attribute of the precondition tag of My.Account.Bad.get is not valid.", TestName = "A set accessor attribute on a property without set accessor.")]
    [TestCase("/// <precondition condition=\"Count &gt; 0\" accessor=\"init\" cref=\"System.ArgumentException\"/>\npublic int Bad => 0;", "CAWD6001: The accessor attribute of the precondition tag of My.Account.Bad.get is not valid.", TestName = "An accessor attribute that is not get or set.")]
    [TestCase("/// <precondition condition=\"Count &gt; 0\" accessor=\"set\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }", "CAWD6001: The accessor attribute of the precondition tag of My.Account.Bad() is not valid.", TestName = "A set accessor attribute on a method.")]
    [TestCase("/// <precondition condition=\"Make&lt;Hidden&gt;() &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Bad() { }\npublic static int Make<T>() => 0;\nprivate class Hidden { }", "CAWD6001: The condition Make<Hidden>() > 0 of the precondition tag of My.Account.Bad() is not valid.", TestName = "A type argument of a method less accessible than the member.")]
    [TestCase("private int Hidden;\n/// <precondition condition=\"value &gt; Hidden\" accessor=\"set\" cref=\"System.ArgumentException\"/>\npublic int Bad { get; set; }", "CAWD6001: The condition value > Hidden of the precondition tag of My.Account.Bad.set is not valid.", TestName = "A private field in the precondition of a public set accessor.")]
    [TestCase("internal class Inner\n{\nprivate int X;\n/// <precondition condition=\"X &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Bad() { }\n}", "CAWD6001: The condition X > 0 of the precondition tag of My.Account.Inner.Bad() is not valid.", TestName = "A private field in the precondition of a protected method of an internal type.")]
    public void TestInvalidCondition(string members, string expected)
    {
        ContractConditions Conditions = CreateConditions(members, out ErrorRecovery Recovery, out IMethodSymbol Method);

        List<BoundCondition> BoundList = Conditions.GetBoundConditions(Method);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(BoundList, Is.Empty);
        Assert.That(Recovery.GetUnsupportedFeatures().Select(p => p.Message), Is.EqualTo([expected]));
    }

    [TestCase("/// <precondition condition=\"Hidden &gt; 0 &amp;&amp; this.Check() &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Good() { }\nprotected int Hidden;\nprotected int Check() => 1;", TestName = "Protected members of this.")]
    [TestCase("/// <precondition condition=\"-x &lt; 0 &amp;&amp; !(x == 0) &amp;&amp; s!.Length &gt; 0 &amp;&amp; Read(in x)\" cref=\"System.ArgumentException\"/>\npublic void Good(int x, string? s) { }\npublic static bool Read(in int x) => true;", TestName = "Operators and an in argument without side effect.")]
    [TestCase("/// <postcondition condition=\"(from x in Items join y in Items on x equals y into g let z = x select z into q select q).Count() &gt;= 0\"/>\npublic void Good() { }", TestName = "A query with all the clauses that declare a variable.")]
    [TestCase("/// <precondition condition=\"Items.All(x =&gt; x &gt; 0) &amp;&amp; new { A = 1 }.A &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Good() { }", TestName = "A lambda and an anonymous type.")]
    [TestCase("/// <postcondition condition=\"Make(result: 1) == new { result = 1 }.result\"/>\npublic void Good() { }\npublic static int Make(int result) => result;", TestName = "The name result as an argument name and a member name.")]
    [TestCase("/// <postcondition condition=\"result == Count\"/>\npublic int Good() => Count;", TestName = "The result keyword.")]
    [TestCase("/// <postcondition condition=\"result.Length &gt;= 0\"/>\npublic string Good() => string.Empty;", TestName = "A member of the result.")]
    [TestCase("/// <postcondition condition=\"Items.All(x =&gt; x is int v &amp;&amp; v &gt;= 0)\"/>\npublic void Good() { }", TestName = "A lambda parameter and a pattern variable in a postcondition.")]
    [TestCase("/// <precondition condition=\"x is T\" cref=\"System.ArgumentException\"/>\npublic void Good<T>(object x) { }", TestName = "A type parameter.")]
    [TestCase("/// <precondition condition=\"o is System.Collections.Generic.List&lt;int&gt;\" cref=\"System.ArgumentException\"/>\npublic void Good(object o) { }", TestName = "A generic type whose type arguments are accessible.")]
    [TestCase("/// <x:precondition condition=\"false\" cref=\"System.ArgumentException\"/>\n/// <precondition condition=\"Count &gt; 0\" cref=\"System.ArgumentException\"/>\npublic void Good() { }", TestName = "A tag with a prefix, which is ignored.")]
    [TestCase("private int Hidden;\n/// <precondition condition=\"value &gt; Hidden\" accessor=\"set\" cref=\"System.ArgumentException\"/>\npublic int Good { get; private set; }", TestName = "A private field in the precondition of a private set accessor.")]
    [TestCase("internal class Inner\n{\nprotected int X;\n/// <precondition condition=\"X &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Good() { }\n}", TestName = "A protected field in the precondition of a protected method of an internal type.")]
    [TestCase("internal class Inner\n{\nprotected internal int X;\n/// <precondition condition=\"X &gt; 0\" cref=\"System.ArgumentException\"/>\nprotected void Good() { }\n}", TestName = "A protected internal field in the precondition of a protected method of an internal type.")]
    public void TestValidCondition(string members)
    {
        ContractConditions Conditions = CreateConditions(members, out ErrorRecovery Recovery, out IMethodSymbol Method);

        List<BoundCondition> BoundList = Conditions.GetBoundConditions(Method);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(BoundList, Has.Count.EqualTo(1));
        Assert.That(Recovery.GetUnsupportedFeatures(), Is.Empty);
    }

    [Test]
    public void TestCachedConditions()
    {
        const string Members = "/// <postcondition condition=\"result == Count\"/>\npublic int Good() => Count;";

        ContractConditions Conditions = CreateConditions(Members, out _, out IMethodSymbol Method);
        List<BoundCondition> First = Conditions.GetBoundConditions(Method);
        List<BoundCondition> Second = Conditions.GetBoundConditions(Method);

        Assert.That(Second, Is.SameAs(First));
    }

    // The second condition gives a nullable warning, since the test of the first one tells the compiler that the parameter can be null.
    [Test]
    public void TestWarningAsError()
    {
        const string Source = """
            #nullable enable
            using System.Linq;

            public class Account
            {
                /// <precondition condition="items is not null" cref="System.ArgumentNullException"/>
                /// <precondition condition="items.Any()" cref="System.ArgumentException"/>
                public void Good(System.Collections.Generic.IEnumerable<int> items) { }
            }
            """;

        CSharpCompilation Regular = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        CSharpCompilation Strict = Regular.WithOptions(Regular.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error));
        IMethodSymbol Method = Strict.GetSymbolsWithName("Good", SymbolFilter.Member).OfType<IMethodSymbol>().Single();
        ErrorRecovery Recovery = new();
        ContractConditions Conditions = new(new SourceCompilations([Strict]), Recovery);

        List<BoundCondition> BoundList = Conditions.GetBoundConditions(Method);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(BoundList, Has.Count.EqualTo(2));
        Assert.That(Recovery.GetUnsupportedFeatures(), Is.Empty);
    }

    private static ContractConditions CreateConditions(string members, out ErrorRecovery recovery, out IMethodSymbol method)
    {
        string Source = $$"""
            using System.Linq;

            namespace My
            {
                public class Account
                {
                    public int Count;
                    public int[] Items = [];

            {{members}}
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        ISymbol Member = Compilation.GetSymbolsWithName(p => p is "Good" or "Bad", SymbolFilter.Member).Single();

        // The accessor of a property is the set accessor if there is one, as the cases with an accessor attribute expect.
        method = Member switch
        {
            IPropertySymbol Property => Property.SetMethod ?? Property.GetMethod ?? throw new AssertionException("The property has no accessor."),
            IMethodSymbol Method => Method,
            _ => throw new AssertionException("The member is not a method or a property."),
        };
        recovery = new();

        return new ContractConditions(new SourceCompilations([Compilation]), recovery);
    }
}
