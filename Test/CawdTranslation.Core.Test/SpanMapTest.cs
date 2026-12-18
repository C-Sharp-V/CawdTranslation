namespace CSharpV.Cawd.Translation.Core.Test;

using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal class SpanMapTest
{
    // The copy has two conditions: three characters at 10 that come from 100 to 102 in the source, and two at 20 that come from 200 and 201.
    [TestCase(0, 2, 0, 2, TestName = "A span before the conditions is unchanged.")]
    [TestCase(13, 2, 13, 15, TestName = "A span between the conditions is unchanged.")]
    [TestCase(30, 1, 30, 31, TestName = "A span after the conditions is unchanged.")]
    [TestCase(11, 1, 101, 102, TestName = "A span inside a condition.")]
    [TestCase(11, 10, 101, 103, TestName = "A span that ends after a condition ends with it.")]
    [TestCase(11, 0, 101, 102, TestName = "An empty span covers its character.")]
    [TestCase(21, 1, 201, 202, TestName = "A span inside the second condition.")]
    public void TestMap(int start, int length, int expectedStart, int expectedEnd)
    {
        SpanMap Map = new();

        Map.Add(10, [100, 101, 102]);
        Map.Add(20, [200, 201]);

        Assert.That(Map.Map(new TextSpan(start, length)), Is.EqualTo(TextSpan.FromBounds(expectedStart, expectedEnd)));
    }
}
