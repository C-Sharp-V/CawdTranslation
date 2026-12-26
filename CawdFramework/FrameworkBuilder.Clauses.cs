namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <content>
/// Copies the <c>requires</c> and <c>ensures</c> clauses of the methods and functions without body, and of the constructors, of the Dafny models of the derivable classes to the manifest,
/// with the names of the declarations that the translation library writes (see the Derivable Classes section of the specification).
/// </content>
internal sealed partial class FrameworkBuilder
{
    // The keyword of a clause of a method or a function, at the beginning of a line of a Dafny model.
    private static readonly Regex ClauseKeywordRegex = new(@"^(?<Keyword>requires|ensures|modifies|reads|decreases)\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The list of the named return values of a method, or the named result of a function, after the parameters.
    private static readonly Regex ReturnListRegex = new(@"\G\s*(?:returns|:)\s*\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // The old operator of Dafny, which a clause of a constructor of a derivable class cannot use.
    private static readonly Regex OldRegex = new(@"(?<![A-Za-z0-9_'?.])old\s*\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // An identifier, the name of an item of a list of type parameters or of parameters.
    private static readonly Regex IdentifierRegex = new(@"[A-Za-z_][A-Za-z0-9_']*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Gets the clauses of the instance methods and framework functions without body of the derivable classes declared in a Dafny model, taken from the trait
    /// of each class, with the names of the type parameters of the trait and of the member, of the parameters and of the return values replaced with those of
    /// the redeclaration that the translation library writes, matched by position.
    /// </summary>
    /// <param name="framework">The description of the framework, without member clauses.</param>
    /// <param name="references">The compilation that references the reference assemblies.</param>
    /// <param name="typeList">The declared types.</param>
    /// <param name="untranslatedList">The lines of the audit report for the conditions of the catalog that give no clause.</param>
    /// <returns>The clauses of each member that has some, sorted by ID.</returns>
    /// <exception cref="BuilderException">The declaration of a member in a model doesn't have as many type parameters, parameters and return values as its
    /// redeclaration.</exception>
    private ImmutableArray<ManifestMemberClauses> GetMemberClauses(FrameworkDescription framework, CSharpCompilation references, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, List<string> untranslatedList)
    {
        using TranslationSession Session = new(new TranslatorOptions(), framework, [], isBuildingFramework: true, references);
        List<ManifestMemberClauses> MemberList = [];

        foreach (INamedTypeSymbol Symbol in typeList.Where(p => p.Declared.IsModeled && p.Declared.IsDerivable).Select(p => p.Symbol))
        {
            string TraitName = Session.Names.GetFrameworkTypeNames(Symbol)[0];
            DafnyWriter Redeclarations = new();
            DafnyWriter TypeArguments = new();
            bool IsFirst = true;

            Session.Redeclarations.WriteInheritedFrameworkMembers(Redeclarations, Symbol, new HashSet<ISymbol>(SymbolEqualityComparer.Default), Counterpart.Approximate, ref IsFirst);
            Session.Types.WriteOwnTypeArguments(TypeArguments, Symbol, Counterpart.Approximate);

            List<string> TypeParameterNames = GetListNames(TypeArguments.Text, 0, isTypeParameterList: true, out _);

            foreach (DafnyModel Model in inputs.Models)
            {
                AddModelClauses(MemberList, Session, framework, Symbol, Model, TraitName, Redeclarations.Text, TypeParameterNames);
                AddConstructorClauses(MemberList, Session, Symbol, Model, TypeParameterNames);
            }
        }

        foreach (INamedTypeSymbol Symbol in typeList.Where(p => !p.Declared.IsModeled).Select(p => p.Symbol))
            AddCatalogClauses(MemberList, Session, framework, Symbol, untranslatedList);

        return [.. MemberList.OrderBy(p => p.Id, StringComparer.Ordinal)];
    }

    // The clauses that the contract catalog gives to the members of a type that is not modeled.
    private static void AddCatalogClauses(List<ManifestMemberClauses> memberList, TranslationSession session, FrameworkDescription framework, INamedTypeSymbol type, List<string> untranslatedList)
    {
        foreach (IMethodSymbol Member in session.FrameworkTypes.GetFrameworkMembers(type).Where(framework.IsDeclaredMethod))
        {
            CatalogClauses Clauses = session.FrameworkTypes.GetMemberClauses(Member);

            if (!Clauses.Requires.IsEmpty || !Clauses.Ensures.IsEmpty)
                memberList.Add(new ManifestMemberClauses(GetId(Member), [.. Clauses.Requires, .. Clauses.Ensures]));

            untranslatedList.AddRange(Clauses.Untranslated.Select(p => $"- `` {GetId(Member)} ``: `` {p.Condition} `` ({p.Reason})"));
        }
    }

    // The clauses of the members of a derivable class in the trait of a model, if the model declares it.
    private static void AddModelClauses(List<ManifestMemberClauses> memberList, TranslationSession session, FrameworkDescription framework, INamedTypeSymbol type, DafnyModel model, string traitName, string redeclarations, List<string> typeParameterNames)
    {
        string Text = CommentRegex.Replace(model.Content, " ");

        foreach (Match Trait in TypeDeclarationRegex.Matches(Text).Where(p => p.Groups["Name"].Value == traitName))
        {
            if (!TryGetBody(Text, Trait.Index + Trait.Length, out string TraitBody))
                continue;

            List<string> ModelTypeParameterNames = GetListNames(Text, Trait.Index + Trait.Length, isTypeParameterList: true, out _);
            IEnumerable<IMethodSymbol> Members = session.FrameworkTypes.GetFrameworkMembers(type)
                                                        .Concat(type.GetMembers().OfType<IMethodSymbol>().Where(p => framework.IsFunction(p, out _)))
                                                        .Where(p => !p.IsStatic && p.MethodKind != MethodKind.Constructor)
                                                        .Distinct<IMethodSymbol>(SymbolEqualityComparer.Default);

            foreach (IMethodSymbol Member in Members)
            {
                string Name = session.Names.GetFrameworkMemberName(Member);

                if (!TryGetDeclarationClauses(TraitBody, Name, out List<string> ModelNames, out List<string> ClauseList) || ClauseList.Count == 0)
                    continue;

                if (!TryGetDeclarationClauses(redeclarations, Name, out List<string> RedeclarationNames, out _) ||
                    ModelNames.Count != RedeclarationNames.Count ||
                    ModelTypeParameterNames.Count != typeParameterNames.Count)
                {
                    throw new BuilderException(BuilderExitCode.InvalidInput, $"The declaration of '{Name}' in '{model.Path}' doesn't have the type parameters, the parameters and the return values that the translation library redeclares");
                }

                Dictionary<string, string> NameTable = new(StringComparer.Ordinal);

                for (int i = 0; i < ModelTypeParameterNames.Count; i++)
                    NameTable[ModelTypeParameterNames[i]] = typeParameterNames[i];

                for (int i = 0; i < ModelNames.Count; i++)
                    NameTable[ModelNames[i]] = RedeclarationNames[i];

                memberList.Add(new ManifestMemberClauses(GetId(Member), [.. ClauseList.Select(p => ClauseText.ReplaceNames(p, NameTable))]));
            }
        }
    }

    // The clauses of the constructors of a derivable class in its class of a model, if the model declares it, with the names of the type parameters of the class
    // and of the parameters of each constructor replaced with those of the translation library, matched by position.
    private static void AddConstructorClauses(List<ManifestMemberClauses> memberList, TranslationSession session, INamedTypeSymbol type, DafnyModel model, List<string> typeParameterNames)
    {
        string Text = CommentRegex.Replace(model.Content, " ");
        string ClassName = session.Names.GetFrameworkTypeNames(type)[1];

        foreach (Match Class in TypeDeclarationRegex.Matches(Text).Where(p => p.Groups["Name"].Value == ClassName))
        {
            if (!TryGetBody(Text, Class.Index + Class.Length, out string ClassBody))
                continue;

            List<string> ModelTypeParameterNames = GetListNames(Text, Class.Index + Class.Length, isTypeParameterList: true, out _);

            foreach (IMethodSymbol Constructor in session.FrameworkTypes.GetFrameworkMembers(type).Where(p => p.MethodKind == MethodKind.Constructor))
            {
                string Name = session.Names.GetFrameworkMemberName(Constructor);

                if (!TryGetDeclarationClauses(ClassBody, Name, out List<string> ModelNames, out List<string> ClauseList) || ClauseList.Count == 0)
                    continue;

                List<string> ParameterNames = [.. Constructor.Parameters.Select(session.Names.GetParameterName)];

                if (ModelNames.Count != ParameterNames.Count || ModelTypeParameterNames.Count != typeParameterNames.Count)
                    throw new BuilderException(BuilderExitCode.InvalidInput, $"The declaration of '{Name}' in '{model.Path}' doesn't have the parameters of the constructor that the translation library redeclares");

                if (ClauseList.FirstOrDefault(OldRegex.IsMatch) is string OldClause)
                    throw new BuilderException(BuilderExitCode.InvalidInput, $"The clause '{OldClause}' of '{Name}' in '{model.Path}' uses old, which a constructor of a derivable class cannot use");

                Dictionary<string, string> NameTable = new(StringComparer.Ordinal);

                for (int i = 0; i < ModelTypeParameterNames.Count; i++)
                    NameTable[ModelTypeParameterNames[i]] = typeParameterNames[i];

                for (int i = 0; i < ModelNames.Count; i++)
                    NameTable[ModelNames[i]] = ParameterNames[i];

                memberList.Add(new ManifestMemberClauses(GetId(Constructor), [.. ClauseList.Select(p => ClauseText.ReplaceNames(p, NameTable))]));
            }
        }
    }

    /// <summary>
    /// Gets the names declared by the header of the declaration of a member, if it has no body, and its <c>requires</c> and <c>ensures</c> clauses. A clause
    /// begins on a line that begins with its keyword, and continues until the next line that begins with the keyword of a clause, or the end of the declaration.
    /// </summary>
    /// <param name="body">The body of a type, or redeclarations.</param>
    /// <param name="name">The name of the member.</param>
    /// <param name="names">The names of the type parameters, of the parameters and of the named return values of the member, in order.</param>
    /// <param name="clauseList">The clauses, each on a single line.</param>
    /// <returns><see langword="true"/> if the member is declared without body; otherwise, <see langword="false"/>.</returns>
    private static bool TryGetDeclarationClauses(string body, string name, out List<string> names, out List<string> clauseList)
    {
        Match? Declaration = DeclarationNameRegex.Matches(body).FirstOrDefault(p => p.Groups["Name"].Value == name);

        names = [];
        clauseList = [];

        if (Declaration is null)
            return false;

        int HeaderStart = Declaration.Index + Declaration.Length;
        string[] Lines = body[HeaderStart..FindDeclarationEnd(body, HeaderStart)].Split('\n');

        // The opening brace of a body begins a line of the model.
        if (Lines.Any(p => p.TrimStart().StartsWith('{')))
            return false;

        int HeaderLineCount = Lines.TakeWhile(p => !ClauseKeywordRegex.IsMatch(p.Trim())).Count();

        names = GetHeaderNames(string.Join(" ", Lines.Take(HeaderLineCount)));
        clauseList = GetClauses(Lines.Skip(HeaderLineCount));

        return true;
    }

    // The end of a member declaration: the beginning of the next declaration, or the end of the body.
    private static int FindDeclarationEnd(string body, int headerStart)
    {
        Match NextName = DeclarationNameRegex.Match(body, headerStart);
        Match NextKeyword = DeclarationKeywordRegex.Match(body, headerStart);
        int End = body.Length;

        if (NextName.Success)
            End = Math.Min(End, NextName.Index);

        if (NextKeyword.Success)
            End = Math.Min(End, NextKeyword.Index);

        return End;
    }

    // The requires and ensures clauses among the lines of the clauses of a declaration, each joined on a single line.
    private static List<string> GetClauses(IEnumerable<string> lines)
    {
        List<string> ClauseList = [];
        string? Clause = null;

        foreach (string Line in lines.Select(p => p.Trim()).Where(p => p.Length > 0 && p != "}"))
        {
            if (ClauseKeywordRegex.Match(Line) is { Success: true } Keyword)
            {
                AddClause(ClauseList, Clause);
                Clause = Keyword.Groups["Keyword"].Value is "requires" or "ensures" ? Line : null;
            }
            else if (Clause is not null)
            {
                Clause = $"{Clause} {Line}";
            }
        }

        AddClause(ClauseList, Clause);
        return ClauseList;
    }

    private static void AddClause(List<string> clauseList, string? clause)
    {
        if (clause is not null)
            clauseList.Add(clause);
    }

    // The names declared by the header of a member after its name: its type parameters, its parameters, and its named return values or result.
    private static List<string> GetHeaderNames(string header)
    {
        List<string> NameList = GetListNames(header, 0, isTypeParameterList: true, out int Index);
        int ParameterStart = header.IndexOf('(', Index);

        if (ParameterStart < 0)
            return NameList;

        NameList.AddRange(GetListNames(header, ParameterStart, isTypeParameterList: false, out Index));

        if (ReturnListRegex.Match(header, Index) is { Success: true } Returns)
            NameList.AddRange(GetListNames(header, Returns.Index + Returns.Length - 1, isTypeParameterList: false, out _));

        return NameList;
    }

    /// <summary>
    /// Gets the names of the items of a list of type parameters, enclosed in angle brackets, or of parameters, enclosed in parentheses.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The position where the list can begin, after white space.</param>
    /// <param name="isTypeParameterList">Whether the list is a list of type parameters, whose names are the first identifier of each item, rather than a list of
    /// parameters, whose names are the last identifier before the colon of each item, after modifiers such as <c>ghost</c>.</param>
    /// <param name="end">The position after the list, or <paramref name="start"/> if there is no list.</param>
    /// <returns>The names, or an empty list if there is no list.</returns>
    private static List<string> GetListNames(string text, int start, bool isTypeParameterList, out int end)
    {
        List<string> NameList = [];
        char Opening = isTypeParameterList ? '<' : '(';
        int Index = start;

        while (Index < text.Length && char.IsWhiteSpace(text[Index]))
            Index++;

        end = start;

        if (Index >= text.Length || text[Index] != Opening)
            return NameList;

        int Depth = 0;
        int ItemStart = Index + 1;

        for (; Index < text.Length; Index++)
        {
            Depth += text[Index] switch { '<' or '(' or '[' => 1, '>' or ')' or ']' => -1, _ => 0 };

            if ((Depth == 1 && text[Index] == ',') || Depth == 0)
            {
                AddItemName(NameList, text[ItemStart..Index], isTypeParameterList);
                ItemStart = Index + 1;
            }

            if (Depth == 0)
                break;
        }

        end = Index + 1;
        return NameList;
    }

    private static void AddItemName(List<string> nameList, string item, bool isTypeParameterList)
    {
        int Colon = item.IndexOf(':', StringComparison.Ordinal);
        MatchCollection Identifiers = IdentifierRegex.Matches(isTypeParameterList || Colon < 0 ? item : item[..Colon]);

        if (Identifiers.Count > 0)
            nameList.Add(isTypeParameterList ? Identifiers[0].Value : Identifiers[^1].Value);
    }
}
