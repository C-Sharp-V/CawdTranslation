namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the conditions of the contract catalog to the clauses of generated declarations (see the Contract Clauses section of the framework specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="externals">The external types.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">Binds the conditions of the catalog.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="isBuildingFramework">Whether the declarations of the framework are being generated. Otherwise, the manifest lists the clauses of its members.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed partial class CatalogClauseWriter(FrameworkDescription framework, ExternalTypes externals, DafnyNames names, CatalogConditions conditions, MethodAnalysis analysis, TypeWriter types, ErrorRecovery recovery, DependencyTracker dependencies, TranslationState state, bool isBuildingFramework, IValueWriter valueWriter)
{
    private const string RequiresText = "requires ";
    private const string EnsuresText = "ensures ";
    private const string ResultNotNullText = "result != null";

    private readonly Dictionary<IMethodSymbol, CatalogClauses> ClauseTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the clauses of the declaration of a member in its own type.
    /// </summary>
    /// <param name="method">The method, the constructor or the accessor, without source.</param>
    /// <param name="signature">The declaration that gives the types.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <returns>The clauses.</returns>
    public CatalogClauses GetClauses(IMethodSymbol method, IMethodSymbol signature, bool isThrowing)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (!ClauseTable.TryGetValue(Method, out CatalogClauses? Clauses))
        {
            Clauses = !isBuildingFramework && framework.TryGetType(Method.ContainingType, out _) ? GetFrameworkClauses(Method) : CreateClauses(Method, signature, isThrowing);
            ClauseTable[Method] = Clauses;
        }

        return Clauses;
    }

    /// <summary>
    /// Replaces the names that the clauses of a member use with those of a declaration that redeclares, overrides or implements it.
    /// </summary>
    /// <param name="clauses">The clauses of the member.</param>
    /// <param name="member">The member, constructed with the type arguments of the type of the declaration.</param>
    /// <param name="declaration">The method that gives the names of the parameters of the declaration.</param>
    /// <returns>The clauses of the declaration.</returns>
    public CatalogClauses ReplaceNames(CatalogClauses clauses, IMethodSymbol member, IMethodSymbol declaration)
    {
        if (clauses.Requires.IsEmpty && clauses.Ensures.IsEmpty)
            return clauses;

        Dictionary<string, string> NameTable = GetNameTable(member, declaration.OriginalDefinition);

        return clauses with
        {
            Requires = [.. clauses.Requires.Select(p => ClauseText.ReplaceNames(p, NameTable))],
            Ensures = [.. clauses.Ensures.Select(p => ClauseText.ReplaceNames(p, NameTable))],
        };
    }

    /// <summary>
    /// Gets the preconditions of a method whose call is not translated, with the arguments of the call instead of the parameters. Only the arguments of the parameters that a condition uses are written.
    /// </summary>
    /// <param name="method">The method, without source.</param>
    /// <param name="getArgument">Gets the translated argument of a parameter.</param>
    /// <returns>The conditions that can be translated, each with the first parameter that it uses, if any.</returns>
    /// <exception cref="UnsupportedException">An argument is not supported.</exception>
    public IEnumerable<(string Condition, IParameterSymbol? Parameter)> GetCallConditions(IMethodSymbol method, Func<IParameterSymbol, string> getArgument)
    {
        foreach (CatalogCondition Condition in conditions.GetConditions(method.OriginalDefinition).Where(p => !p.IsPostcondition && p.Operation is not null))
        {
            Dictionary<string, string> ArgumentTable = new(StringComparer.Ordinal);
            IParameterSymbol? FirstParameter = null;

            foreach (IParameterReferenceOperation Reference in Condition.Operation.DescendantsAndSelf().OfType<IParameterReferenceOperation>())
            {
                IParameterSymbol Parameter = method.OriginalDefinition.Parameters[Condition.Member.Parameters.First(p => p.Name == Reference.Parameter.Name).Ordinal];

                FirstParameter ??= Parameter;
                ArgumentTable[Reference.Parameter.Name] = getArgument(Parameter);
            }

            if (TryTranslate(method.OriginalDefinition, method.OriginalDefinition, Condition, p => ArgumentTable.GetValueOrDefault(p, "this"), out string Text, out ImmutableArray<INamedTypeSymbol> DependencyList, out _))
            {
                foreach (INamedTypeSymbol Dependency in DependencyList)
                    dependencies.RequireType(Dependency);

                yield return (Text, FirstParameter);
            }
        }
    }

    private CatalogClauses GetFrameworkClauses(IMethodSymbol method)
        => new()
        {
            Requires = [.. framework.GetMemberClauses(method).Where(p => p.StartsWith(RequiresText, StringComparison.Ordinal))],
            Ensures = [.. framework.GetMemberClauses(method).Where(p => p.StartsWith(EnsuresText, StringComparison.Ordinal))],
        };

    // An override has the requires clauses that all the methods it follows have, since Dafny doesn't let it require more, and their ensures clauses, which it
    // must guarantee, before its own.
    private CatalogClauses CreateClauses(IMethodSymbol method, IMethodSymbol signature, bool isThrowing)
    {
        List<CatalogClauses> FollowedList = [.. Identifiers.GetFollowedMethods(method, framework).Where(p => p.OriginalDefinition.DeclaringSyntaxReferences.IsEmpty).Select(p => ReplaceNames(GetClauses(p, signature, isThrowing), p, method))];
        List<string> RequiresList = [];
        List<string> EnsuresList = [];
        List<INamedTypeSymbol> DependencyList = [.. FollowedList.SelectMany(p => p.Dependencies)];
        List<(string Condition, string Reason)> UntranslatedList = [];

        if (FollowedList.Count > 0)
            RequiresList.AddRange(FollowedList[0].Requires.Where(p => FollowedList.All(q => q.Requires.Contains(p))));

        if (IsResultNeverNull(method, signature))
            EnsuresList.Add(FormatEnsures(ResultNotNullText, isThrowing));

        EnsuresList.AddRange(FollowedList.SelectMany(p => p.Ensures).Where(p => !EnsuresList.Contains(p)).Distinct(StringComparer.Ordinal));

        foreach (CatalogCondition Condition in conditions.GetConditions(method))
        {
            if (!TryTranslate(method, signature, Condition, p => GetParameterText(p, method, Condition, isThrowing), out string Text, out ImmutableArray<INamedTypeSymbol> OwnDependencyList, out string Reason))
            {
                if (Reason.Length > 0)
                    UntranslatedList.Add((Condition.Text, Reason));

                continue;
            }

            DependencyList.AddRange(OwnDependencyList);

            string Clause = Condition.IsPostcondition ? FormatEnsures(Text, isThrowing) : $"{RequiresText}{Text}";
            List<string> ClauseList = Condition.IsPostcondition ? EnsuresList : RequiresList;

            if (ClauseList.Contains(Clause))
                continue;

            if (!Condition.IsPostcondition && FollowedList.Count > 0)
                UntranslatedList.Add((Condition.Text, "a method that it overrides or implements doesn't have this precondition"));
            else
                ClauseList.Add(Clause);
        }

        return new CatalogClauses { Requires = [.. RequiresList], Ensures = [.. EnsuresList], Dependencies = [.. DependencyList], Untranslated = [.. UntranslatedList] };
    }

    private static string FormatEnsures(string condition, bool isThrowing)
        => isThrowing ? $"{EnsuresText}result.Normal? ==> ({(condition == ResultNotNullText ? "result.value != null" : condition)})" : $"{EnsuresText}{condition}";

    /// <summary>
    /// Gets whether the C# result type of a method is a reference type that cannot be <see langword="null"/>, while that of the declaration that gives its Dafny types can be.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="signature">The declaration that gives the types.</param>
    /// <returns><see langword="true"/> if only the C# type excludes <see langword="null"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsResultNeverNull(IMethodSymbol method, IMethodSymbol signature)
        => TypeRules.GetResultType(method) is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.NotAnnotated } &&
           TypeRules.GetResultType(signature) is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.Annotated };

    // The names of the parameters by position, and the type arguments of the type and of the method.
    private Dictionary<string, string> GetNameTable(IMethodSymbol member, IMethodSymbol declaration)
    {
        IMethodSymbol Definition = member.OriginalDefinition;
        List<ITypeParameterSymbol> ParameterList = TypeRules.GetAllTypeParameters(Definition.ContainingType);
        List<ITypeSymbol> ArgumentList = TypeRules.GetAllTypeArguments(member.ContainingType);
        Dictionary<string, string> NameTable = new(StringComparer.Ordinal);

        for (int i = 0; i < ParameterList.Count; i++)
        {
            DafnyWriter Argument = new();

            types.WriteType(Argument, ArgumentList[i], Counterpart.Approximate, Location.None);
            NameTable[names.GetTypeParameterName(ParameterList[i], Location.None)] = Argument.Text;
        }

        for (int i = 0; i < Definition.TypeParameters.Length; i++)
            NameTable[names.GetTypeParameterName(Definition.TypeParameters[i], Location.None)] = names.GetTypeParameterName(declaration.TypeParameters[i], Location.None);

        for (int i = 0; i < Definition.Parameters.Length; i++)
        {
            NameTable[names.GetParameterName(Definition.Parameters[i])] = names.GetParameterName(declaration.Parameters[i]);

            if (Definition.Parameters[i].RefKind == RefKind.Ref)
                NameTable[names.GetIncomingName(Definition.Parameters[i])] = names.GetIncomingName(declaration.Parameters[i]);
        }

        return NameTable;
    }

    // The text of a condition, or false with the reason why it is not translated, or with an empty reason if the condition always holds.
    private bool TryTranslate(IMethodSymbol method, IMethodSymbol signature, CatalogCondition condition, Func<string, string> getParameterText, out string text, out ImmutableArray<INamedTypeSymbol> dependencyList, out string reason)
    {
        text = string.Empty;
        dependencyList = [];
        reason = condition.IsValueTypeNullTest ? string.Empty : condition.Failure;

        if (condition.Operation is not IOperation Operation)
            return false;

        List<IOperation> ConjunctList = [.. GetConjuncts(Operation).Where(p => !IsAlwaysTrue(p))];

        if (ConjunctList.Count == 0)
            return false;

        List<INamedTypeSymbol> OwnDependencyList = [];
        DafnyWriter Writer = new();

        try
        {
            reason = ConjunctList.Select(p => FindObstacle(p, method, signature, condition)).FirstOrDefault(p => p.Length > 0) ?? string.Empty;

            if (reason.Length > 0)
                return false;

            dependencies.RunDeferred(OwnDependencyList, () => recovery.RunTentatively(() => WriteCondition(Writer, ConjunctList, method, condition, getParameterText)));
        }
        catch (UnsupportedException args)
        {
            reason = args.Feature.Message;
            return false;
        }

        if (OwnDependencyList.FirstOrDefault(p => !externals.IsResolvedType(p)) is INamedTypeSymbol Unresolved)
        {
            reason = $"the type {Unresolved.ToDisplayString()} is not declared";
            return false;
        }

        text = Writer.Text;
        dependencyList = [.. OwnDependencyList];
        return true;
    }

    private void WriteCondition(DafnyWriter writer, List<IOperation> conjunctList, IMethodSymbol method, CatalogCondition condition, Func<string, string> getParameterText)
    {
        IMethodSymbol Synthetic = condition.Synthetic ?? throw new InvalidOperationException("The condition is not bound.");
        List<ITypeParameterSymbol> TypeParameterList = [.. TypeRules.GetAllTypeParameters(condition.Member.ContainingType), .. condition.Member.TypeParameters];
        BodyContext? PreviousBody = state.CurrentBody;
        string? PreviousThis = state.ThisReplacement;
        bool WasInMethodClause = state.IsInMethodClause;

        state.CurrentBody = null;
        state.ThisReplacement = null;
        state.IsInMethodClause = !analysis.IsExternalGetterAccessor(method) && !framework.IsFunction(method, out _);

        foreach (IParameterSymbol Parameter in Synthetic.Parameters)
        {
            DafnyWriter Name = new();

            Name.WriteText(getParameterText(Parameter.Name), Counterpart.Approximate);
            state.ParameterSubstitutionTable[Parameter] = Name;
        }

        for (int i = 0; i < Synthetic.TypeParameters.Length; i++)
            names.Substitute(Synthetic.TypeParameters[i], TypeParameterList[i]);

        try
        {
            for (int i = 0; i < conjunctList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(" && ", Counterpart.Approximate);

                WriteBoolean(writer, conjunctList[i]);
            }
        }
        finally
        {
            state.CurrentBody = PreviousBody;
            state.ThisReplacement = PreviousThis;
            state.IsInMethodClause = WasInMethodClause;

            foreach (IParameterSymbol Parameter in Synthetic.Parameters)
                _ = state.ParameterSubstitutionTable.Remove(Parameter);

            foreach (ITypeParameterSymbol TypeParameter in Synthetic.TypeParameters)
                names.RemoveSubstitution(TypeParameter);
        }
    }

    // The parameters of the member at the same positions, this, or the return value: result, the call of the function for a getter declared as one, or the
    // normal value of the Outcome of a method that can throw, whose out and ref parameters follow the return value.
    private string GetParameterText(string name, IMethodSymbol method, CatalogCondition condition, bool isThrowing)
    {
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(method);

        if (name == CatalogConditions.ThisParameterName)
            return "this";

        if (name == CatalogConditions.ResultParameterName)
        {
            return analysis.IsExternalGetterAccessor(method) ? $"{names.GetName(IdentifierKind.Method, names.GetMethodSignature(method), method.Name, Location.None)}()" :
                   !isThrowing ? ContractConditions.ResultKeyword :
                   ReferenceParameterList.Count > 0 ? $"{ContractConditions.ResultKeyword}.value.0" :
                   $"{ContractConditions.ResultKeyword}.value";
        }

        IParameterSymbol Parameter = method.Parameters[condition.Member.Parameters.First(p => p.Name == name).Ordinal];

        return !condition.IsPostcondition && Parameter.RefKind == RefKind.Ref ? names.GetIncomingName(Parameter) :
               condition.IsPostcondition && isThrowing && DeclarationRules.IsReferenceParameter(Parameter) ? $"{ContractConditions.ResultKeyword}.value.{ReferenceParameterList.IndexOf(Parameter) + 1}" :
               names.GetParameterName(Parameter);
    }
}
