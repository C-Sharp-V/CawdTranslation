namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <content>
/// Generates the declarations of the declared types that are not modeled, and computes the excluded methods (see the Operations, Type Declarations and Method
/// Declarations sections of the specification).
/// </content>
internal sealed partial class FrameworkBuilder
{
    private const string ModelMembersMark = "// <members of ";

    // The names of the functions that the translation library requires of collections (see the Foreach Statement and Spread Elements sections of its specification).
    private const string ElementsName = "Elements";
    private const string FromElementsName = "FromElements";

    // The name declared by a method, a function, a predicate, a lemma or a constructor of a Dafny model, after its attributes.
    private static readonly Regex DeclarationNameRegex = new(@"\b(?:method|function|predicate|lemma|constructor)\b(?:\s*\{:[^}]*\})*\s+(?<Name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The name declared by a function or a predicate of a Dafny model, after its attributes.
    private static readonly Regex FunctionDeclarationRegex = new(@"\b(?:function|predicate)\b(?:\s*\{:[^}]*\})*\s+(?<Name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The name declared by a type of a Dafny model, after its attributes.
    private static readonly Regex TypeDeclarationRegex = new(@"\b(?:trait|class|datatype|codatatype|newtype)\b(?:\s*\{:[^}]*\})*\s+(?<Name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The keyword of a declaration, which ends the declaration of a type that has no body.
    private static readonly Regex DeclarationKeywordRegex = new(@"\b(?:trait|class|datatype|codatatype|newtype|type|function|method|predicate|lemma|const|module|import)\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // A comment of a Dafny model, which can contain braces.
    private static readonly Regex CommentRegex = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Generates the declaration of each declared type that is not modeled, and adds to <paramref name="excludedList"/> the members whose declaration cannot be
    /// generated, with a warning, and the members of the modeled types that their models don't declare.
    /// </summary>
    /// <param name="framework">The description of the framework.</param>
    /// <param name="references">The compilation that references the reference assemblies.</param>
    /// <param name="typeList">The declared types, in the ordinal order of their IDs.</param>
    /// <param name="excludedList">The excluded methods.</param>
    /// <returns>The generated files, with their path in the temporary directory.</returns>
    private List<(string Path, string Content)> GenerateDeclarations(FrameworkDescription framework, CSharpCompilation references, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, List<string> excludedList)
    {
        using TranslationSession Session = new(new TranslatorOptions(), framework, [], isBuildingFramework: true, references);
        List<(string Path, string Content)> FileList = [];
        List<INamedTypeSymbol> ModeledList = [.. typeList.Where(p => p.Declared.IsModeled).Select(p => p.Symbol)];

        foreach ((ManifestType Declared, INamedTypeSymbol Symbol) in typeList)
        {
            if (Declared.IsModeled)
            {
                ImmutableArray<string> TypeNames = Session.Names.GetFrameworkTypeNames(Symbol);
                ImmutableArray<IMethodSymbol> Members = Session.FrameworkTypes.GetFrameworkMembers(Symbol);

                CheckModelNames(Session, framework, Symbol, TypeNames, [.. ModeledList.Where(p => Session.Names.GetFrameworkTypeNames(p).Intersect(TypeNames, StringComparer.Ordinal).Any())]);

                ImmutableHashSet<string> ModelNameSet = GetModelNames(TypeNames);

                AddModelMembers(Session, Symbol, [.. Members.Where(p => !ModelNameSet.Contains(Session.Names.GetFrameworkMemberName(p)))], excludedList);
                continue;
            }

            string Content = Session.FrameworkTypes.GenerateFrameworkType(Symbol, out string FileName, out ImmutableArray<ExcludedMember> ExcludedMembers);

            AddExcludedMembers(ExcludedMembers, excludedList);
            FileList.Add((FileName, Content));
        }

        return Models.FirstOrDefault(p => p.Content.Contains(ModelMembersMark, StringComparison.Ordinal)) is DafnyModel Unknown
            ? throw new BuilderException(BuilderExitCode.InvalidInput, $"'{Unknown.Path}' asks for the members of a type that is not a modeled type of the manifest")
            : FileList;
    }

    private void AddExcludedMembers(ImmutableArray<ExcludedMember> members, List<string> excludedList)
    {
        foreach (ExcludedMember Member in members)
        {
            WriteWarning($"'{Member.Id}' is excluded: {Member.Feature.Message}");
            excludedList.Add(Member.Id);
        }
    }

    // The members that the model of a type doesn't declare: for a static class, they are generated from the contract catalog, in place of a comment of the
    // model, // <members of <<type>>>. They are excluded if no model has this comment.
    private void AddModelMembers(TranslationSession session, INamedTypeSymbol type, ImmutableArray<IMethodSymbol> members, List<string> excludedList)
    {
        string Mark = $"{ModelMembersMark}{type.ToDisplayString()}>";

        if (!Models.Any(p => p.Content.Contains(Mark, StringComparison.Ordinal)))
        {
            excludedList.AddRange(members.Select(GetId));
            return;
        }

        if (!type.IsStatic)
            throw new BuilderException(BuilderExitCode.InvalidInput, $"the members of '{GetId(type)}' cannot be generated in its model: it is not a static class");

        string Declarations = session.FrameworkTypes.GenerateMembers(members, out ImmutableArray<ExcludedMember> ExcludedMembers);

        AddExcludedMembers(ExcludedMembers, excludedList);
        ModelMemberSet.UnionWith(members.Select(GetId).Except(ExcludedMembers.Select(p => p.Id), StringComparer.Ordinal));
        Models = [.. Models.Select(p => p with { Content = p.Content.Replace(Mark, Declarations, StringComparison.Ordinal) })];
    }

    // Each method, function or constructor that a model declares for a modeled type has the name of a member of the type, or of another modeled type that
    // shares one of its declarations, as float and double share FloatValue.
    private void CheckModelNames(TranslationSession session, FrameworkDescription framework, INamedTypeSymbol type, ImmutableArray<string> typeNames, List<INamedTypeSymbol> sharingTypes)
    {
        HashSet<string> AllowedSet = new(StringComparer.Ordinal);

        foreach (INamedTypeSymbol SharingType in sharingTypes)
            AllowedSet.UnionWith(GetAllowedNames(session, framework, SharingType));

        foreach (DafnyModel Model in Models)
            foreach (string Name in GetTypeBodies(Model.Content, typeNames).SelectMany(p => DeclarationNameRegex.Matches(p)).Select(p => p.Groups["Name"].Value))
                if (!AllowedSet.Contains(Name))
                    throw new BuilderException(BuilderExitCode.InvalidInput, $"'{Name}' in '{Model.Path}' is not the name of a member of '{GetId(type)}'");
    }

    // The names that a model can declare for a modeled type: a member that the framework declares, a framework function, an instance member of a declared
    // base type, which the class of the type redeclares, a name that the translation library uses for collections, or a fixed name of the model of
    // ImmutableArray<T>, ReadOnlySpan<T> or Span<T>.
    private static HashSet<string> GetAllowedNames(TranslationSession session, FrameworkDescription framework, INamedTypeSymbol type)
    {
        ImmutableArray<IMethodSymbol> Members = session.FrameworkTypes.GetFrameworkMembers(type);
        IEnumerable<IMethodSymbol> Functions = type.GetMembers().OfType<IMethodSymbol>().Where(p => framework.IsFunction(p, out _));
        IEnumerable<IMethodSymbol> Inherited = TypeRules.GetNetBases(type)
                                                                 .Where(p => framework.IsFollowed(type, p) && framework.TryGetType(p, out _))
                                                                 .SelectMany(p => session.FrameworkTypes.GetFrameworkMembers(p).Concat(p.GetMembers().OfType<IMethodSymbol>().Where(q => framework.IsFunction(q, out _))))
                                                                 .Where(p => !p.IsStatic && p.MethodKind != MethodKind.Constructor);
        HashSet<string> AllowedSet = new(StringComparer.Ordinal) { ElementsName, FromElementsName };

        AllowedSet.UnionWith(Members.Concat(Functions).Concat(Inherited).Select(session.Names.GetFrameworkMemberName));
        AllowedSet.UnionWith(type.GetMembers().OfType<IFieldSymbol>().Where(framework.IsFieldFunction).Select(session.Names.GetFieldName));

        if (GetId(type) == TypeRules.ImmutableArrayId)
            _ = AllowedSet.Add(CollectionWriter.ToReadOnlyListName);

        if (GetId(type) == TypeRules.ReadOnlySpanId)
            AllowedSet.UnionWith(SpanWriter.SpanModelNames);

        if (GetId(type) == TypeRules.WritableSpanId)
            AllowedSet.UnionWith(SpanWriter.WritableSpanModelNames);

        return AllowedSet;
    }

    // The names declared by the members of a modeled type: those in the bodies of its declarations in the Dafny models, such as its trait and its class. A
    // member of another type with the same name, such as Add(`0) in another collection, is not a member of the type.
    private ImmutableHashSet<string> GetModelNames(ImmutableArray<string> typeNames)
        => [.. Models.SelectMany(p => GetTypeBodies(p.Content, typeNames)).SelectMany(p => DeclarationNameRegex.Matches(p)).Select(p => p.Groups["Name"].Value)];

    // The bodies of the declarations of a model whose names are given, without comments.
    private static IEnumerable<string> GetTypeBodies(string content, ImmutableArray<string> typeNames)
    {
        string Text = CommentRegex.Replace(content, " ");

        foreach (Match Declaration in TypeDeclarationRegex.Matches(Text).Where(p => typeNames.Contains(p.Groups["Name"].Value)))
            if (TryGetBody(Text, Declaration.Index + Declaration.Length, out string Body))
                yield return Body;
    }

    // The body of a type declaration, enclosed in braces after its header, unless another declaration begins first. Attributes, such as {:nowarn}, are
    // enclosed in balanced braces, which the body can contain.
    private static bool TryGetBody(string text, int headerStart, out string body)
    {
        int BodyStart = FindBodyStart(text, headerStart);

        body = string.Empty;

        if (BodyStart < 0 || DeclarationKeywordRegex.Match(text, headerStart, BodyStart - headerStart).Success)
            return false;

        int Depth = 0;

        for (int i = BodyStart; i < text.Length; i++)
        {
            Depth += text[i] switch { '{' => 1, '}' => -1, _ => 0 };

            if (Depth == 0)
            {
                body = text[BodyStart..(i + 1)];
                return true;
            }
        }

        return false;
    }

    // The opening brace of the body, the first brace that doesn't begin an attribute.
    private static int FindBodyStart(string text, int headerStart)
    {
        for (int i = text.IndexOf('{', headerStart); i >= 0; i = text.IndexOf('{', i + 1))
            if (i + 1 >= text.Length || text[i + 1] != ':')
                return i;

        return -1;
    }

    // The framework functions, with whether their declaration in the Dafny model of their type has a body and a requires clause. A class derived from a
    // derivable class redeclares the functions without body.
    private ImmutableArray<ManifestFunction> GetFunctionBodies(FrameworkDescription framework, ImmutableArray<ManifestFunction> functions, CSharpCompilation references)
    {
        using TranslationSession Session = new(new TranslatorOptions(), framework, [], isBuildingFramework: true);

        return [.. functions.Select(p => p with { HasBody = HasModelBody(Session, p, references), HasPrecondition = HasModelPrecondition(Session, p, references) })];
    }

    private bool HasModelPrecondition(TranslationSession session, ManifestFunction function, CSharpCompilation references)
        => TryGetFunctionNames(session, function, references, out ImmutableArray<string> TypeNames, out string Name) &&
           Models.SelectMany(p => GetTypeBodies(p.Content, TypeNames))
                        .Any(p => FunctionDeclarationRegex.Matches(p).Any(q => q.Groups["Name"].Value == Name && HasRequiresClause(p, q.Index + q.Length)));

    // The names of the type of a framework function, and its own name.
    private static bool TryGetFunctionNames(TranslationSession session, ManifestFunction function, CSharpCompilation references, out ImmutableArray<string> typeNames, out string name)
    {
        ISymbol? Symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(function.Id, references);

        typeNames = Symbol is null ? [] : session.Names.GetFrameworkTypeNames(Symbol.ContainingType);
        name = Symbol switch
        {
            IMethodSymbol Method => session.Names.GetFrameworkMemberName(Method),
            IFieldSymbol Field => session.Names.GetFieldName(Field),
            _ => string.Empty,
        };

        return name.Length > 0;
    }

    // Whether a line of a declaration begins with requires, before its body, whose opening brace begins a line.
    private static bool HasRequiresClause(string body, int headerStart)
        => body[headerStart..FindDeclarationEnd(body, headerStart)].Split('\n').Select(p => p.Trim()).TakeWhile(p => !p.StartsWith('{')).Any(p => p.StartsWith("requires", StringComparison.Ordinal));

    private bool HasModelBody(TranslationSession session, ManifestFunction function, CSharpCompilation references)
    {
        if (!TryGetFunctionNames(session, function, references, out ImmutableArray<string> TypeNames, out string Name))
            return false;

        IEnumerable<string> Bodies = Models.SelectMany(p => GetTypeBodies(p.Content, TypeNames));

        return Bodies.Any(p => FunctionDeclarationRegex.Matches(p).Any(q => q.Groups["Name"].Value == Name && TryGetBody(p, q.Index + q.Length, out _)));
    }

    // A Dafny class that derives from each derivable class of the models, with the redeclarations that the translation library writes in the class of a class
    // that derives from it, or an empty string if there is none.
    private static string CreateDerivableProbe(FrameworkDescription framework, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList)
    {
        using TranslationSession Session = new(new TranslatorOptions(), framework, [], isBuildingFramework: true);
        DafnyWriter Writer = new();
        int Number = 0;

        foreach (INamedTypeSymbol Symbol in typeList.Where(p => p.Declared.IsModeled && p.Declared.IsDerivable).Select(p => p.Symbol))
        {
            bool IsFirst = true;

            Number++;
            Writer.WriteText($"class Probe{Number}", Counterpart.Approximate);
            Session.Types.WriteOwnTypeArguments(Writer, Symbol, Counterpart.Approximate);
            Writer.WriteText($" extends {Session.Names.GetFrameworkTypeNames(Symbol)[0]}", Counterpart.Approximate);
            Session.Types.WriteOwnTypeArguments(Writer, Symbol, Counterpart.Approximate);
            Writer.WriteLine();
            Writer.Write("{", Counterpart.Approximate);
            Writer.WriteLine();
            Writer.Indent();
            Session.Redeclarations.WriteInheritedFrameworkMembers(Writer, Symbol, new HashSet<ISymbol>(SymbolEqualityComparer.Default), Counterpart.Approximate, ref IsFirst);

            foreach (IMethodSymbol Constructor in Symbol.InstanceConstructors.Where(p => !framework.GetMemberClauses(p).IsEmpty))
            {
                Writer.WriteLine();
                Session.Redeclarations.WriteBaseConstructorRedeclaration(Writer, Constructor, Counterpart.Approximate);
            }

            Writer.Unindent();
            Writer.Write("}", Counterpart.Approximate);
            Writer.WriteLine();
        }

        return Writer.Text;
    }

    private static string GetId(ISymbol symbol)
        => symbol.GetDocumentationCommentId() ?? symbol.Name;
}
