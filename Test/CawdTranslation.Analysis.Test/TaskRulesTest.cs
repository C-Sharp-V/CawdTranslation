namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class TaskRulesTest
{
    [TestCase("Task<int>", "int")]
    [TestCase("System.Threading.Tasks.ValueTask<string>", "string")]
    [TestCase("global::Task<long>", "long")]
    [TestCase("Task", null)]
    [TestCase("Tuple<int, int>", null)]
    [TestCase("System.Tuple<int, int>", null)]
    [TestCase("global::Tuple<int, int>", null)]
    [TestCase("int[]", null)]
    [TestCase("System.Threading.Tasks.Task", null)]
    public void TestTaskResultText(string returnType, string? expected)
        => Assert.That(TaskRules.GetTaskResultText(SyntaxFactory.ParseTypeName(returnType)), Is.EqualTo(expected));

    [TestCase("public void Run() { System.Func<System.Threading.Tasks.Task> f = async () => await System.Threading.Tasks.Task.Delay(1); }", "CAWD6003: An async lambda is not supported.", TestName = "An async lambda.")]
    [TestCase("public async void Run() => await System.Threading.Tasks.Task.Delay(1);", "CAWD6003: The async method Probe.Run() returns void.", TestName = "An async method that returns void.")]
    [TestCase("public void Run() { async void Local() => await System.Threading.Tasks.Task.Delay(1); }", "CAWD6003: The async method Local() returns void.", TestName = "An async local function that returns void.")]
    [TestCase("public async System.Threading.Tasks.Task Run() => await System.Threading.Tasks.Task.Delay(1);", null, TestName = "An async method that returns a task.")]
    [TestCase("public void Run() { async System.Threading.Tasks.Task<int> Local() => await System.Threading.Tasks.Task.FromResult(1); }", null, TestName = "An async local function that returns a task.")]
    public void TestAsyncModifier(string member, string? expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"public class Probe {{ {member} }}");
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        SyntaxToken Modifier = Tree.GetRoot().DescendantTokens().Single(p => p.IsKind(SyntaxKind.AsyncKeyword));
        SyntaxNode Declaration = Modifier.Parent ?? throw new AssertionException("The modifier has no parent.");
        ISymbol Member = Compilation.GetSemanticModel(Tree).GetDeclaredSymbol(Declaration) ?? Compilation.GetSemanticModel(Tree).GetSymbolInfo(Declaration).Symbol ?? throw new AssertionException("The declaration has no symbol.");

        if (expected is null)
            Assert.That(() => TaskRules.CheckAsyncModifier(Modifier, Member), Throws.Nothing);
        else
            Assert.That(() => TaskRules.CheckAsyncModifier(Modifier, Member), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }
}
