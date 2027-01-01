namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using NUnit.Framework;

// These tests check the contracts of System.Math and System.MathF in the contract catalog, which are trusted, without Dafny.
[TestFixture]
internal class MathContractTest
{
    private const string MethodPrefix = "M:";

    // The methods with a contract without postcondition, or without contract, that no Dafny model declares: see the framework specification.
    private static readonly ImmutableArray<string> NoPostconditionMethods =
    [
        "System.Math.BigMul(System.Int64,System.Int64)",
        "System.Math.BigMul(System.Int64,System.Int64,System.Int64@)",
        "System.Math.BigMul(System.UInt64,System.UInt64)",
        "System.Math.BigMul(System.UInt64,System.UInt64,System.UInt64@)",
        "System.Math.DivRem(System.Int16,System.Int16)",
        "System.Math.DivRem(System.Int32,System.Int32,System.Int32@)",
        "System.Math.DivRem(System.Int64,System.Int64,System.Int64@)",
        "System.Math.DivRem(System.SByte,System.SByte)",
    ];

    // The methods whose result depends on the sign of zero, and those with an out parameter.
    private static readonly ImmutableArray<string> NotFunctionNames = ["Atan2", "CopySign", "Pow", "ReciprocalEstimate", "ReciprocalSqrtEstimate"];

    // Each condition is true for the methods of .NET, with special and random arguments. A call that meets the preconditions doesn't throw, and the result of a
    // framework function doesn't depend on the sign of zero.
    [Test]
    public void TestConditions()
    {
        AssemblyLoadContext Context = new(nameof(MathContractTest), isCollectible: true);

        try
        {
            Assembly Program = Load(Context, MathContractSource.Create(GetFunctions()));
            object? Result = Program.GetType("MathCheck")?.GetMethod("Run")?.Invoke(obj: null, parameters: null);

            Assert.That(Result, Is.EqualTo(Array.Empty<string>()));
        }
        finally
        {
            Context.Unload();
        }
    }

    // Each method has a model or a postcondition, except those of the list.
    [Test]
    public void TestCoverage()
    {
        HashSet<string> ModeledSet = GetModeledMethods();
        IEnumerable<MethodInfo> NoPostconditionList = MathContractSource.Methods.Where(p => !MathContractSource.TryGetContract(p, out MethodContract Contract) || Contract.Contract.Postconditions.IsEmpty);

        Assert.That(NoPostconditionList.Select(MathContractSource.GetSignature).Where(p => !ModeledSet.Contains(p)), Is.EqualTo(NoPostconditionMethods));
    }

    // All the methods are framework functions, except those whose result depends on the sign of zero, and those with an out parameter.
    [Test]
    public void TestFunctions()
    {
        HashSet<string> FunctionSet = GetFunctions();
        IEnumerable<MethodInfo> ExpectedList = MathContractSource.Methods.Where(p => !NotFunctionNames.Contains(p.Name, StringComparer.Ordinal) && !p.GetParameters().Any(q => q.IsOut));

        Assert.That(FunctionSet, Is.EquivalentTo(ExpectedList.Select(MathContractSource.GetSignature)));
    }

    private static HashSet<string> GetFunctions()
        => [.. ManifestSourceReader.Read(ReadResource("ManifestSource.json")).Functions.Select(p => p.Id[MethodPrefix.Length..]).Where(p => p.StartsWith("System.Math.", StringComparison.Ordinal) || p.StartsWith("System.MathF.", StringComparison.Ordinal))];

    // The model has a comment with the name and the parameters of each method, before its declaration.
    private static HashSet<string> GetModeledMethods()
    {
        string Model = ReadResource("Models/System.Runtime/FloatingPoint.dfy");
        HashSet<string> ModeledSet = new(StringComparer.Ordinal);

        foreach (MethodInfo Method in MathContractSource.Methods)
        {
            string Signature = MathContractSource.GetSignature(Method);
            string Name = Builder.GetName(IdentifierKind.Method, Signature[$"{Method.DeclaringType}.".Length..]);

            if (GetTrait(Model, $"T:{Method.DeclaringType}").Contains($" {Name}(", StringComparison.Ordinal))
                _ = ModeledSet.Add(Signature);
        }

        return ModeledSet;
    }

    private static string GetTrait(string model, string id)
    {
        int Start = model.IndexOf($"trait {Builder.GetName(IdentifierKind.Trait, id)} ", StringComparison.Ordinal);

        return model[Start..model.IndexOf("\n}", Start, StringComparison.Ordinal)];
    }

    private static string ReadResource(string name)
    {
        Assembly Assembly = typeof(BuilderInputs).Assembly;
        string Name = Assembly.GetManifestResourceNames().Single(p => p.Replace('\\', '/') == name);

        using Stream Stream = Assembly.GetManifestResourceStream(Name) ?? throw new InvalidOperationException($"The resource {name} is missing.");
        using StreamReader Reader = new(Stream);

        return Reader.ReadToEnd();
    }

    private static Assembly Load(AssemblyLoadContext context, string source)
    {
        string[] AssemblyPaths = $"{AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")}".Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        CSharpCompilation Compilation = CSharpCompilation.Create("MathCheck",
                                                                 [CSharpSyntaxTree.ParseText(source)],
                                                                 AssemblyPaths.Select(p => MetadataReference.CreateFromFile(p)),
                                                                 new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using MemoryStream Stream = new();
        EmitResult Result = Compilation.Emit(Stream);

        Assert.That(Result.Diagnostics.Where(p => p.Severity == DiagnosticSeverity.Error).Select(p => $"{p}"), Is.Empty);

        Stream.Position = 0;

        return context.LoadFromStream(Stream);
    }
}
