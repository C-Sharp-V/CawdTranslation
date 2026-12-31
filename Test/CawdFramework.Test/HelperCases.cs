namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// Verifies or translates the cases of the contract helpers. Each class is a case, and all those with the same expected result are in one program, so that
// Dafny runs once for all of them.
internal static class HelperCases
{
    // Dafny proves all the methods.
    public static void CheckProved(string types, string cases)
    {
        int ExitCode = EndToEnd.Verify(Translate(types, cases), out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // Dafny reports an error in each class of the cases, and in no other one.
    public static void CheckRefused(string types, string cases, int count)
    {
        TranslationResult Result = Translate(types, cases);

        _ = EndToEnd.Verify(Result, out string Output);

        string[] ErrorLines = [.. Output.Split('\n').Where(p => p.Contains(": Error:", StringComparison.Ordinal))];
        string[] ClassNames = [.. Regex.Matches(cases, @"\bclass (\w+)").Select(p => p.Groups[1].Value)];
        string[] RefusedNames = [.. Result.DafnyFiles.Where(p => ErrorLines.Any(q => q.Contains(p.Name, StringComparison.Ordinal))).Select(p => GetClassName(Result, p))];

        using IDisposable Scope = Assert.EnterMultipleScope();

        Assert.That(ClassNames, Has.Length.EqualTo(count));
        Assert.That(RefusedNames, Is.EquivalentTo(ClassNames), Output);
    }

    // The translation contains some text, without running Dafny.
    public static void CheckTranslated(string types, string cases, string[] fragments)
    {
        string Content = string.Join('\n', Translate(types, cases).DafnyFiles.Select(p => p.Content));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (string Fragment in fragments)
            Assert.That(Content, Does.Contain(Fragment));
    }

    // The name of the file of a class is that of its trait, whose hash identifies the class.
    private static string GetClassName(TranslationResult result, DafnyFile file)
    {
        string Hash = Path.GetFileNameWithoutExtension(file.Name).Split('_')[^1];

        return result.IdentifiersHashTable.FirstOrDefault(p => p.Key.EndsWith(Hash, StringComparison.Ordinal)).Value?.Source ?? string.Empty;
    }

    private static TranslationResult Translate(string types, string cases)
    {
        string Source = $"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Globalization;
            using System.Linq;
            using System.Text.RegularExpressions;

            {types}

            {cases}
            """;
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Sample", Trees), Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        return Result;
    }
}
