namespace CSharpV.Cawd.Translation.Analysis.Test;

using CSharpV.Cawd.Translation.Analysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class TaskRulesTest
{
    [TestCase("Task<int>", "int")]
    [TestCase("System.Threading.Tasks.ValueTask<string>", "string")]
    [TestCase("global::Task<long>", "long")]
    [TestCase("Task", null)]
    [TestCase("System.Threading.Tasks.Task", null)]
    public void TestTaskResultText(string returnType, string? expected)
        => Assert.That(TaskRules.GetTaskResultText(SyntaxFactory.ParseTypeName(returnType)), Is.EqualTo(expected));
}
