namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the framework constructor that the last constructor of a chain calls, the base constructor of the chain, when the framework manifest lists
/// clauses for it: its redeclaration as a method, its call in the Dafny constructors, and the base facts of the body method of the last constructor (see the
/// Exception Classes section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The ensures keyword at the beginning of a clause of the framework manifest.
    private static readonly Regex EnsuresKeywordRegex = new(@"^ensures\s+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Writes the redeclaration, as a method without body, of a framework constructor with clauses: the hash of the constructor with the <c>k_</c> prefix, the
    /// parameters that its clauses use, the frame clause of all methods, and its clauses, with each name of a type parameter of its class replaced with its type
    /// argument. The framework builder uses the same redeclaration to check the Dafny models of derivable classes.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="baseConstructor">The framework constructor, of a class constructed with the type arguments of the derived class.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="baseConstructor"/> is <see langword="null"/>.</exception>
    public void WriteBaseConstructorRedeclaration(DafnyWriter writer, IMethodSymbol baseConstructor, Counterpart counterpart)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(baseConstructor);

        bool IsFirst = true;

        writer.WriteText("method {:axiom} ", counterpart);
        writer.Write(GetBaseConstructorName(baseConstructor), counterpart);
        writer.Write("(", counterpart);

        foreach (IParameterSymbol Parameter in GetUsedParameters(baseConstructor))
        {
            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            WriteParameter(writer, Parameter, syntax: null, Parameter.Type);
        }

        writer.Write(")", counterpart);
        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
        WriteMemberClauses(writer, baseConstructor, baseConstructor.ContainingType, counterpart);
    }

    // The redeclarations of the base constructors with clauses of the constructor chains of a class, once each.
    private void WriteBaseConstructorRedeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, ref bool isFirst)
    {
        HashSet<string> WrittenSet = new(StringComparer.Ordinal);
        List<IMethodSymbol> BaseConstructorList = [];

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !IsExcludedMember(p)))
        {
            // The constructor reports the features of its chain that are not supported.
            _ = Recovery.Recover(() =>
            {
                if (GetBaseConstructor(GetChain(Constructor)[^1]) is IMethodSymbol BaseConstructor && WrittenSet.Add(GetBaseConstructorName(BaseConstructor)))
                    BaseConstructorList.Add(BaseConstructor);
            });
        }

        foreach (IMethodSymbol BaseConstructor in BaseConstructorList)
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            WriteBaseConstructorRedeclaration(writer, BaseConstructor, counterpart);
        }
    }

    // The framework constructor with clauses that the last constructor of a chain calls, implicitly or with its initializer, as a constructor of the base class
    // of the class of the link, constructed with its type arguments; or null if it calls none.
    private IMethodSymbol? GetBaseConstructor(ConstructorLink link)
    {
        INamedTypeSymbol? Base = link.Class.BaseType;

        if (link.CallsThis ||
            link.Class.TypeKind != TypeKind.Class ||
            Base is null ||
            Base.SpecialType == SpecialType.System_Object ||
            !Base.DeclaringSyntaxReferences.IsEmpty ||
            !framework.TryGetType(Base, out _))
        {
            return null;
        }

        IMethodSymbol? Target = link.InitializerSyntax is SyntaxNode Initializer
            ? Sources.GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol
            : Base.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        IMethodSymbol? BaseConstructor = Target is null ? null : Base.InstanceConstructors.FirstOrDefault(p => p.OriginalDefinition.Equals(Target.OriginalDefinition, SymbolEqualityComparer.Default));

        return BaseConstructor is not null && !framework.GetMemberClauses(BaseConstructor).IsEmpty ? BaseConstructor : null;
    }

    private string GetBaseConstructorName(IMethodSymbol baseConstructor)
        => GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(baseConstructor), baseConstructor.ContainingType.Name, Location.None);

    // The parameters of a framework constructor whose names appear in its clauses.
    private List<IParameterSymbol> GetUsedParameters(IMethodSymbol baseConstructor)
    {
        HashSet<string> NameSet = GetClauseNames(framework.GetMemberClauses(baseConstructor));

        return [.. baseConstructor.Parameters.Where(p => NameSet.Contains(GetParameterName(p)))];
    }

    private static HashSet<string> GetClauseNames(IEnumerable<string> clauses)
        => new(clauses.SelectMany(p => ClauseNameRegex.Matches(p).Cast<Match>()).Select(p => p.Value), StringComparer.Ordinal);

    // this.<<#name>>(<<arguments>>);, the call of the redeclaration of the base constructor of the chain, if it has clauses.
    private void WriteBaseConstructorCall(DafnyWriter writer, ConstructorLink last)
    {
        if (GetBaseConstructor(last) is not IMethodSymbol BaseConstructor)
            return;

        Counterpart CallCounterpart = GetBaseCounterpart(last);

        writer.WriteText("this.", CallCounterpart);
        writer.Write(GetBaseConstructorName(BaseConstructor), CallCounterpart);
        writer.WriteText($"({string.Join(", ", GetUsedParameters(BaseConstructor).Select(GetParameterName))});", CallCounterpart);
        writer.WriteLine();
    }

    // The base facts give requires clauses to the body method of the last constructor of a chain: the postconditions of its base constructor that use none of
    // its parameters.
    private void WriteBaseFacts(DafnyWriter writer, ConstructorLink link)
    {
        if (GetBaseConstructor(link) is not IMethodSymbol BaseConstructor)
            return;

        ImmutableArray<string> Clauses = framework.GetMemberClauses(BaseConstructor);
        HashSet<string> ParameterNameSet = new(BaseConstructor.Parameters.Select(GetParameterName), StringComparer.Ordinal);
        Counterpart FactCounterpart = GetBaseCounterpart(link);
        Dictionary<string, string> ArgumentTable = GetTypeArgumentTable(BaseConstructor.ContainingType, FactCounterpart);

        writer.Indent();

        foreach (string Clause in Clauses)
        {
            if (EnsuresKeywordRegex.Match(Clause) is not { Success: true } Keyword || GetClauseNames([Clause]).Overlaps(ParameterNameSet))
                continue;

            writer.WriteText($"requires {ReplaceNames(Clause[Keyword.Length..], ArgumentTable)}", FactCounterpart);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    // The base keyword of the initializer of the last constructor of a chain, the base class in the base list of a primary constructor, or the name of the
    // constructor, or of the class for an implicit constructor.
    private static Counterpart GetBaseCounterpart(ConstructorLink last)
        => last.Syntax?.Initializer is ConstructorInitializerSyntax Initializer ? Counterpart.Of(Initializer.ThisOrBaseKeyword) :
           last.Primary?.BaseList?.Types.FirstOrDefault() is BaseTypeSyntax BaseType ? Counterpart.Of(BaseType) :
           CounterpartRules.GetConstructorCounterpart(last);
}
