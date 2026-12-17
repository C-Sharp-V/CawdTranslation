namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the members that classes inherit from the classes of the framework without body, which they redeclare (see the Exception Classes section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The excluded code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="catalog">The contracts of the catalog.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="chains">Finds the constructors that a constructor calls, and the assignments of their first phase.</param>
internal sealed class RedeclarationWriter(FrameworkDescription framework, SourceCompilations sources, ExcludedCode excluded, DafnyNames names, CatalogContracts catalog, TypeWriter types, ErrorRecovery recovery, ParameterWriter parameterLists, MethodPartWriter methodParts, ConstructorChains chains)
{
    // The subset type of the sequences of elements of a derivable collection, declared by the framework.
    private const string BoundedSequenceName = "BoundedSeq";

    // The ensures keyword at the beginning of a clause of the framework manifest.
    private static readonly Regex EnsuresKeywordRegex = new(@"^ensures\s+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // A name in the text of a Dafny clause: an identifier not preceded by a character of an identifier, a question mark, or a dot that is not part of the
    // .. operator of a slice, since a name after a single dot is a member.
    private static readonly Regex ClauseNameRegex = new(@"(?<![A-Za-z0-9_'?])(?<!(?<!\.)\.)[A-Za-z_][A-Za-z0-9_']*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Writes, in the Dafny class of a class that is not abstract and that derives from a class declared in the framework, the redeclaration without body of each
    /// instance method and function of the framework that its trait inherits without body, and that no class of the compilation in its chain of base classes
    /// overrides (see the Exception Classes section of the specification).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="counterpart">The counterpart of the tokens, the name of the class.</param>
    /// <param name="isFirst">Whether no member has been written yet, updated when a member is written.</param>
    public void WriteFrameworkRedeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, ref bool isFirst)
    {
        if (type.IsAbstract)
            return;

        HashSet<ISymbol> OverriddenSet = new(SymbolEqualityComparer.Default);
        INamedTypeSymbol? FrameworkBase = type;

        for (; FrameworkBase is not null && !FrameworkBase.DeclaringSyntaxReferences.IsEmpty; FrameworkBase = FrameworkBase.BaseType)
            foreach (IMethodSymbol Method in FrameworkBase.GetMembers().OfType<IMethodSymbol>())
                for (IMethodSymbol? Overridden = Method.OverriddenMethod; Overridden is not null; Overridden = Overridden.OverriddenMethod)
                    _ = OverriddenSet.Add(Overridden.OriginalDefinition);

        if (FrameworkBase is not null)
        {
            WriteInheritedFrameworkMembers(writer, FrameworkBase, OverriddenSet, counterpart, ref isFirst);
            WriteBaseConstructorRedeclarations(writer, type, counterpart, ref isFirst);
        }
    }

    /// <summary>
    /// Writes the redeclarations without body, with the <c>{:axiom}</c> attribute, of the instance methods and functions without body of a class declared in the
    /// framework and of its base classes, except those in a set of overridden methods: the methods of the framework, the <c>Elements</c> function of a collection,
    /// with the <see cref="BoundedSequenceName"/> type of its elements, and the framework functions without body, with the <c>reads this</c> clause unless they
    /// read no mutable state, each with the clauses of its Dafny model that the framework manifest lists. The framework builder uses the same redeclarations to check the Dafny models of derivable classes.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="frameworkBase">The class declared in the framework, constructed with the type arguments of the derived class.</param>
    /// <param name="overriddenSet">The methods that a class of the compilation overrides, which are not redeclared.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="isFirst">Whether no member has been written yet, updated when a member is written.</param>
    public void WriteInheritedFrameworkMembers(DafnyWriter writer, INamedTypeSymbol frameworkBase, HashSet<ISymbol> overriddenSet, Counterpart counterpart, ref bool isFirst)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(frameworkBase);
        ArgumentNullException.ThrowIfNull(overriddenSet);

        HashSet<string> WrittenSet = new(StringComparer.Ordinal);

        // The trait of a class that derives only from System.Object extends the Dafny object type, rather than the trait of System.Object.
        for (INamedTypeSymbol? Base = frameworkBase; Base is not null && Base.SpecialType != SpecialType.System_Object && framework.TryGetType(Base.OriginalDefinition, out ManifestType? DeclaredType); Base = Base.BaseType)
        {
            if (DeclaredType.IsCollection && WrittenSet.Add(SequenceWriter.ElementsName))
                WriteElementsRedeclaration(writer, Base, DeclaredType, counterpart, ref isFirst);

            foreach (IMethodSymbol Method in Base.GetMembers().OfType<IMethodSymbol>().Where(p => !overriddenSet.Contains(p.OriginalDefinition)))
            {
                ManifestFunction? Function = null;
                bool IsMethod = IsRedeclared(Method);
                bool IsFunction = !IsMethod && IsRedeclaredFunction(Method, out Function);

                if (!IsMethod && !IsFunction)
                    continue;

                string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Method.OriginalDefinition)), Method.Name, Location.None);

                if (!WrittenSet.Add(Name))
                    continue;

                BodyText.WriteSeparator(writer, ref isFirst);

                if (IsFunction)
                    WriteFunctionRedeclaration(writer, Method, Name, Function?.ReadsNoState ?? false, counterpart);
                else
                    WriteMethodRedeclaration(writer, Method, Name, counterpart);

                WriteMemberClauses(writer, Method, Base, counterpart);
            }
        }
    }

    /// <summary>
    /// Replaces names in the text of a Dafny clause, in a single pass. A name is an identifier that is not preceded by a letter, a digit, <c>_</c>, <c>'</c>,
    /// <c>?</c>, or a <c>.</c> that is not part of the <c>..</c> operator of a slice.
    /// </summary>
    /// <param name="clause">The text of the clause.</param>
    /// <param name="nameTable">The replacement of each name to replace.</param>
    /// <returns>The clause, with each name of the table replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="clause"/> or <paramref name="nameTable"/> is <see langword="null"/>.</exception>
    public static string ReplaceNames(string clause, IReadOnlyDictionary<string, string> nameTable)
    {
        ArgumentNullException.ThrowIfNull(clause);
        ArgumentNullException.ThrowIfNull(nameTable);

        return ClauseNameRegex.Replace(clause, p => nameTable.TryGetValue(p.Value, out string? Replacement) ? Replacement : p.Value);
    }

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
        writer.Write(names.GetBaseConstructorName(baseConstructor), counterpart);
        writer.Write("(", counterpart);

        foreach (IParameterSymbol Parameter in GetUsedParameters(baseConstructor))
        {
            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            parameterLists.WriteParameter(writer, Parameter, syntax: null, Parameter.Type);
        }

        writer.Write(")", counterpart);
        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
        WriteMemberClauses(writer, baseConstructor, baseConstructor.ContainingType, counterpart);
    }

    /// <summary>
    /// Gets the framework constructor with clauses that the last constructor of a chain calls, as a constructor of the constructed base class.
    /// </summary>
    /// <param name="link">The link of the last constructor.</param>
    /// <returns>The constructor, or <see langword="null"/> if the last constructor calls none.</returns>
    public IMethodSymbol? GetBaseConstructor(ConstructorLink link)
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
            ? sources.GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol
            : Base.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        IMethodSymbol? BaseConstructor = Target is null ? null : Base.InstanceConstructors.FirstOrDefault(p => p.OriginalDefinition.Equals(Target.OriginalDefinition, SymbolEqualityComparer.Default));

        return BaseConstructor is not null && !framework.GetMemberClauses(BaseConstructor).IsEmpty ? BaseConstructor : null;
    }

    /// <summary>
    /// Gets the parameters of a framework constructor whose names appear in its clauses.
    /// </summary>
    /// <param name="baseConstructor">The framework constructor.</param>
    /// <returns>The parameters.</returns>
    public List<IParameterSymbol> GetUsedParameters(IMethodSymbol baseConstructor)
    {
        HashSet<string> NameSet = GetClauseNames(framework.GetMemberClauses(baseConstructor));

        return [.. baseConstructor.Parameters.Where(p => NameSet.Contains(names.GetParameterName(p)))];
    }

    /// <summary>
    /// Writes the call of the redeclaration of the base constructor of a chain, if it has clauses.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="last">The link of the last constructor of the chain.</param>
    /// <exception cref="UnsupportedException">An argument is not supported.</exception>
    /// <remarks>
    /// this.&lt;&lt;#name&gt;&gt;(&lt;&lt;arguments&gt;&gt;);, the call of the redeclaration of the base constructor of the chain, if it has clauses.
    /// </remarks>
    public void WriteBaseConstructorCall(DafnyWriter writer, ConstructorLink last)
    {
        if (GetBaseConstructor(last) is not IMethodSymbol BaseConstructor)
            return;

        Counterpart CallCounterpart = GetBaseCounterpart(last);

        writer.WriteText("this.", CallCounterpart);
        writer.Write(names.GetBaseConstructorName(BaseConstructor), CallCounterpart);
        writer.WriteText($"({string.Join(", ", GetUsedParameters(BaseConstructor).Select(names.GetParameterName))});", CallCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the base facts of the last constructor of a chain: <c>requires</c> clauses with the postconditions of its base constructor that use none of its parameters.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="link">The link of the last constructor.</param>
    /// <remarks>
    /// The base facts give requires clauses to the body method of the last constructor of a chain: the postconditions of its base constructor that use none of
    /// its parameters.
    /// </remarks>
    public void WriteBaseFacts(DafnyWriter writer, ConstructorLink link)
    {
        if (GetBaseConstructor(link) is not IMethodSymbol BaseConstructor)
            return;

        ImmutableArray<string> Clauses = framework.GetMemberClauses(BaseConstructor);
        HashSet<string> ParameterNameSet = new(BaseConstructor.Parameters.Select(names.GetParameterName), StringComparer.Ordinal);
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

    // The clauses of the member in the Dafny model of its class, listed by the framework manifest, with each name of a type parameter of the class replaced with
    // its type argument.
    private void WriteMemberClauses(DafnyWriter writer, IMethodSymbol method, INamedTypeSymbol frameworkClass, Counterpart counterpart)
    {
        ImmutableArray<string> Clauses = framework.GetMemberClauses(method);

        if (Clauses.IsEmpty)
            return;

        Dictionary<string, string> ArgumentTable = GetTypeArgumentTable(frameworkClass, counterpart);

        writer.Indent();

        foreach (string Clause in Clauses)
        {
            writer.WriteText(ReplaceNames(Clause, ArgumentTable), counterpart);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    private static HashSet<string> GetClauseNames(IEnumerable<string> clauses)
        => new(clauses.SelectMany(p => ClauseNameRegex.Matches(p).Cast<Match>()).Select(p => p.Value), StringComparer.Ordinal);

    // The base keyword of the initializer of the last constructor of a chain, the base class in the base list of a primary constructor, or the name of the
    // constructor, or of the class for an implicit constructor.
    private static Counterpart GetBaseCounterpart(ConstructorLink last)
        => last.Syntax?.Initializer is ConstructorInitializerSyntax Initializer ? Counterpart.Of(Initializer.ThisOrBaseKeyword) :
           last.Primary?.BaseList?.Types.FirstOrDefault() is BaseTypeSyntax BaseType ? Counterpart.Of(BaseType) :
           CounterpartRules.GetConstructorCounterpart(last);

    // The translated type argument of each type parameter of a constructed class, including those of its containing types, by the name of the type parameter.
    private Dictionary<string, string> GetTypeArgumentTable(INamedTypeSymbol constructedClass, Counterpart counterpart)
    {
        List<ITypeParameterSymbol> ParameterList = TypeRules.GetAllTypeParameters(constructedClass.OriginalDefinition);
        List<ITypeSymbol> ArgumentList = TypeRules.GetAllTypeArguments(constructedClass);
        Dictionary<string, string> ArgumentTable = new(StringComparer.Ordinal);

        for (int i = 0; i < ParameterList.Count; i++)
        {
            DafnyWriter ArgumentWriter = new();

            types.WriteType(ArgumentWriter, ArgumentList[i], counterpart, Location.None);
            ArgumentTable[names.GetTypeParameterName(ParameterList[i], Location.None)] = ArgumentWriter.Text;
        }

        return ArgumentTable;
    }

    // The redeclarations of the base constructors with clauses of the constructor chains of a class, once each.
    private void WriteBaseConstructorRedeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, ref bool isFirst)
    {
        HashSet<string> WrittenSet = new(StringComparer.Ordinal);
        List<IMethodSymbol> BaseConstructorList = [];

        foreach (IMethodSymbol Constructor in type.InstanceConstructors.Where(p => !DeclarationRules.IsGeneratedCopyConstructor(p) && !excluded.IsExcludedMember(p)))
        {
            // The constructor reports the features of its chain that are not supported.
            _ = recovery.Recover(() =>
            {
                if (GetBaseConstructor(chains.GetChain(Constructor)[^1]) is IMethodSymbol BaseConstructor && WrittenSet.Add(names.GetBaseConstructorName(BaseConstructor)))
                    BaseConstructorList.Add(BaseConstructor);
            });
        }

        foreach (IMethodSymbol BaseConstructor in BaseConstructorList)
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            WriteBaseConstructorRedeclaration(writer, BaseConstructor, counterpart);
        }
    }

    // function {:axiom} Elements(): BoundedSeq<<<elementType>>>, with reads this unless the function reads no mutable state.
    private void WriteElementsRedeclaration(DafnyWriter writer, INamedTypeSymbol collection, ManifestType declaredType, Counterpart counterpart, ref bool isFirst)
    {
        ITypeSymbol ElementType = TypeRules.GetEnumerableElementType(collection) ?? throw new InvalidOperationException($"The collection {collection.ToDisplayString()} has no element type.");

        BodyText.WriteSeparator(writer, ref isFirst);
        writer.WriteText($"function {{:axiom}} {SequenceWriter.ElementsName}(): {BoundedSequenceName}<", counterpart);
        types.WriteType(writer, ElementType, counterpart, Location.None);
        writer.Write(">", counterpart);
        writer.WriteLine();
        WriteReadsThis(writer, declaredType.ElementsReadsNoState, counterpart);
    }

    // A public instance method or accessor that the framework declares as a method.
    private bool IsRedeclared(IMethodSymbol method)
        => !method.IsStatic &&
           method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet &&
           framework.IsDeclaredMethod(method.OriginalDefinition) &&
           !framework.IsFunction(method.OriginalDefinition, out _);

    // An instance framework function without body in its Dafny model.
    private bool IsRedeclaredFunction(IMethodSymbol method, out ManifestFunction? function)
        => framework.TryGetFunction(method.OriginalDefinition, out function) && !method.IsStatic && !function.HasBody;

    // function {:axiom} <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>, with reads this unless the function reads no mutable state.
    private void WriteFunctionRedeclaration(DafnyWriter writer, IMethodSymbol method, string name, bool readsNoState, Counterpart counterpart)
    {
        writer.WriteText("function {:axiom} ", counterpart);
        writer.Write(name, counterpart);
        methodParts.WriteMethodTypeParameters(writer, method, syntax: null, counterpart);
        types.WithNullableFormContext(method, p =>
        {
            parameterLists.WriteParameters(writer, p, syntax: null);
            writer.WriteText(": ", counterpart);
            types.WriteType(writer, p.ReturnType, counterpart, Location.None);
        });
        writer.WriteLine();
        WriteReadsThis(writer, readsNoState, counterpart);
    }

    // method {:axiom} <<#name>><<typeParameters>>(<<parameters>>) returns (<<returnValues>>), with the frame clause of all methods.
    private void WriteMethodRedeclaration(DafnyWriter writer, IMethodSymbol method, string name, Counterpart counterpart)
    {
        writer.WriteText("method {:axiom} ", counterpart);
        writer.Write(name, counterpart);
        methodParts.WriteMethodTypeParameters(writer, method, syntax: null, counterpart);
        types.WithNullableFormContext(method, p =>
        {
            parameterLists.WriteParameters(writer, p, syntax: null);
            methodParts.WriteReturns(writer, TypeRules.GetResultType(p), DeclarationRules.GetReferenceParameters(p), counterpart, Location.None, catalog.FrameworkMethodCanThrow(method));
        });
        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
    }

    private static void WriteReadsThis(DafnyWriter writer, bool readsNoState, Counterpart counterpart)
    {
        if (readsNoState)
            return;

        writer.Indent();
        writer.WriteText("reads this", counterpart);
        writer.WriteLine();
        writer.Unindent();
    }
}
