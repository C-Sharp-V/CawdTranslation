namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates constructors to the Dafny constructor, with its two phases, and the body method (see the Constructors section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="invariantClauses">Translates the invariants of types.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="normalizations">Translates normalizing accessors.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="initializerConstructors">Finds the initializer constructors.</param>
/// <param name="statements">Translates statements.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="chains">Finds the constructors that a constructor calls, and the assignments of their first phase.</param>
/// <param name="redeclarations">Translates the members that classes inherit from the classes of the framework without body, which they redeclare.</param>
/// <param name="fieldDeclarations">Translates the declarations of fields and of the backing fields of auto-properties.</param>
internal sealed class ConstructorWriter(SourceCompilations sources, DafnyNames names, TypeWriter types, ValueHoister hoister, DefaultValues defaults, ErrorRecovery recovery, InvariantWriter invariantClauses, MutableInvariantWriter mutableInvariants, ContractWriter contracts, NormalizationWriter normalizations, ParameterWriter parameterLists, InitializerConstructors initializerConstructors, StatementWriter statements, MethodPartWriter methodParts, ConstructorChains chains, RedeclarationWriter redeclarations, FieldDeclarationWriter fieldDeclarations)
{
    /// <summary>
    /// Writes the Dafny constructor of a C# constructor, or the initializer constructor of a C# constructor and members of object initializers, which gets their values.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="constructor">The constructor.</param>
    /// <param name="initMembers">The members of the initializer constructor, if any.</param>
    /// <exception cref="UnsupportedException">The constructor is not supported.</exception>
    /// <remarks>
    /// The Dafny constructor of a C# constructor, or the initializer constructor of a C# constructor and members of object initializers, which gets their values.
    /// </remarks>
    public void WriteConstructor(DafnyWriter writer, IMethodSymbol constructor, List<ISymbol>? initMembers = null)
    {
        List<ConstructorLink> Chain = chains.GetChain(constructor);
        Counterpart NameCounterpart = CounterpartRules.GetConstructorCounterpart(Chain[0]);
        List<ISymbol> InitMembers = initMembers ?? [];
        HashSet<ISymbol> InitSet = new(InitMembers, SymbolEqualityComparer.Default);
        string Id = InitializerConstructors.GetConstructorId(constructor, InitMembers);
        List<(string Name, ISymbol Variable, ITypeSymbol Type, Counterpart Counterpart)> InitParameterList = [.. InitMembers.Select(p => (names.GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(Id, p.Name), p.Name, DeclarationRules.GetLocation(p)), p, DeclarationRules.GetMemberType(p), NameCounterpart))];

        CheckChainAssignments(Chain);

        writer.Write("constructor", NameCounterpart);
        writer.WriteSpace();
        writer.Write(names.GetName(IdentifierKind.Constructor, Id, constructor.ContainingType.Name, DeclarationRules.GetLocation(constructor)), NameCounterpart);
        parameterLists.WriteParameters(writer, constructor, Chain[0].ParameterList, InitParameterList);
        writer.WriteLine();
        contracts.WriteRequiresClauses(writer, constructor);

        for (int i = 0; i < InitMembers.Count; i++)
            contracts.WriteInitMemberRequiresClauses(writer, InitMembers[i], InitParameterList[i].Name);

        BodyText.WriteFrame(writer, NameCounterpart);

        // The invariant comes first, so that the postconditions can call the members that require it.
        invariantClauses.WriteInvariantClause(writer, constructor.ContainingType, NameCounterpart);
        contracts.WriteEnsuresClauses(writer, constructor, isThrowing: false);
        writer.Write("{", NameCounterpart);
        writer.WriteLine();
        writer.Indent();

        // The first phase is written in a body context, so that the creations and calls of its values are hoisted before them. A constructor cannot throw.
        BodyContext Context = new(writer, constructor, isThrowing: false, []);

        mutableInvariants.StartBody(Context, hasThis: false, GetFirstPhaseNodes(Chain), NameCounterpart);
        methodParts.WritePrologue(Context, context =>
        {
            WriteDefaults(writer, Chain);
            WriteInitialization(context, Chain, InitSet);

            for (int i = 0; i < InitMembers.Count; i++)
            {
                string Parameter = InitParameterList[i].Name;

                writer.Write(names.GetFieldName(InitMembers[i]), NameCounterpart);
                writer.WriteText(" := ", NameCounterpart);
                normalizations.WriteNormalizedValue(writer, InitMembers[i], p => p.Write(Parameter, NameCounterpart));
                writer.Write(";", NameCounterpart);
                writer.WriteLine();
            }
        });

        Context.Checks?.WriteExitCheck();
        writer.WriteText("new;", NameCounterpart);
        writer.WriteLine();
        mutableInvariants.WriteCreationAsserts(writer, constructor.ContainingType, "this", NameCounterpart, excludedType: redeclarations.GetBaseConstructor(Chain[^1]) is null ? Chain[^1].Class : null);
        WriteBodyCalls(writer, Chain);

        writer.Unindent();
        writer.Write("}", NameCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the body method of a constructor.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="constructor">The constructor.</param>
    /// <exception cref="UnsupportedException">The constructor is not supported.</exception>
    public void WriteConstructorBodyMethod(DafnyWriter writer, IMethodSymbol constructor)
    {
        ConstructorLink Link = ConstructorChains.GetLink(constructor);
        Counterpart NameCounterpart = CounterpartRules.GetConstructorCounterpart(Link);

        if (Link.Syntax is ConstructorDeclarationSyntax Syntax)
        {
            SupportRules.CheckMemberModifiers(Syntax.Modifiers, [], constructor);
            SupportRules.CheckAttributes(constructor, AttributeTarget.Other);
        }

        writer.Write("method", NameCounterpart);
        writer.WriteSpace();
        writer.Write(names.GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(constructor), constructor.ContainingType.Name, DeclarationRules.GetLocation(constructor)), NameCounterpart);
        parameterLists.WriteParameters(writer, constructor, Link.ParameterList);
        writer.WriteLine();
        contracts.WriteRequiresClauses(writer, constructor);
        WritePhaseOneFacts(writer, Link);

        // The body method of the last constructor of a chain is called first, unless a redeclaration of the framework constructor is.
        bool IsFirstBody = chains.GetChain(constructor).Count == 1 && redeclarations.GetBaseConstructor(Link) is null;

        if (IsFirstBody)
            WriteGuardedStateFacts(writer, Link);

        redeclarations.WriteBaseFacts(writer, Link);
        invariantClauses.WriteThisInvariantClause(writer, constructor);
        BodyText.WriteFrame(writer, NameCounterpart);
        contracts.WriteEnsuresClauses(writer, constructor, isThrowing: false);

        _ = chains.GetPhaseOneAssignments(Link, out List<StatementSyntax> RemainingStatements);
        methodParts.WriteBody(writer, constructor, Link.Syntax?.Body, RemainingStatements, Link.Syntax?.ExpressionBody, NameCounterpart, isThrowing: false, isFirstBody: IsFirstBody);
    }

    /// <summary>
    /// Writes the value of a phase one assignment.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="assignment">The assignment.</param>
    /// <exception cref="UnsupportedException">The value is not supported.</exception>
    public void WriteAssignedValue(DafnyWriter writer, PhaseOneAssignment assignment)
    {
        if (assignment.Value is ExpressionSyntax Value)
            writer.Append(hoister.TranslateExpression(Value));
        else if (assignment.Parameter is IParameterSymbol Parameter)
            writer.Write(names.GetParameterName(Parameter), Counterpart.Of(assignment.Target));
    }

    // The phase one facts of a constructor give requires clauses to its body method: the values of the readonly fields assigned in the first phase from a constant or a parameter.
    private void WritePhaseOneFacts(DafnyWriter writer, ConstructorLink link)
    {
        List<PhaseOneAssignment> FactList = chains.GetPhaseOneAssignments(link, out _);

        if (!link.CallsThis)
        {
            foreach (InstanceField Field in DeclarationRules.GetInstanceFields(link.Class))
            {
                if (Field.Initializer is EqualsValueClauseSyntax Initializer)
                    FactList.Add(new(Field, Initializer.Value, Parameter: null, Field.Identifier, Initializer));
                else if (Field.Member is IParameterSymbol Captured && link.Primary is TypeDeclarationSyntax Primary)
                    FactList.Add(new(Field, Value: null, Captured, Field.Identifier, Primary));
            }
        }

        writer.Indent();

        foreach (PhaseOneAssignment Fact in FactList.Where(p => p.Field.IsReadOnly && !initializerConstructors.IsGivenToInitializerConstructor(p.Field.Member) && !normalizations.IsNormalizedMember(p.Field.Member) && IsFactValue(p, link.Constructor) && SupportsEquality(p.Field.Type)))
        {
            Counterpart NameCounterpart = Counterpart.Of(Fact.Target);

            writer.WriteText("requires this.", NameCounterpart);
            writer.Write(names.GetFieldName(Fact.Field.Member), NameCounterpart);
            writer.WriteText(" == ", NameCounterpart);
            WriteAssignedValue(writer, Fact);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    // The values of the guarded state at the end of the first phase give requires clauses to the body method that is called first, which proves the invariant over
    // mutable state of its class: the last value of each field, if it is a constant, a parameter or the default value.
    private void WriteGuardedStateFacts(DafnyWriter writer, ConstructorLink link)
    {
        List<PhaseOneAssignment> AssignmentList = chains.GetPhaseOneAssignments(link, out _);

        writer.Indent();

        foreach (InstanceField Field in DeclarationRules.GetInstanceFields(link.Class).Where(p => HasGuardedStateFact(p, link)))
        {
            PhaseOneAssignment? Last = FindLastAssignment(AssignmentList, Field);
            Counterpart FieldCounterpart = Counterpart.Of(Field.Identifier);
            DafnyWriter Value = new();

            if (Last is not null && IsFactValue(Last, link.Constructor))
                WriteAssignedValue(Value, Last);
            else if (Last is null && defaults.HasDefault(Field.Type))
                defaults.WriteDefault(Value, Field.Type, FieldCounterpart);
            else
                continue;

            writer.WriteText("requires this.", FieldCounterpart);
            writer.Write(names.GetFieldName(Field.Member), FieldCounterpart);
            writer.WriteText(" == ", FieldCounterpart);
            writer.Append(Value);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    private bool HasGuardedStateFact(InstanceField field, ConstructorLink link)
        => mutableInvariants.FindGuardedType(field.Member) is not null && !initializerConstructors.IsGivenToInitializerConstructor(field.Member) && SupportsEquality(field.Type) && !IsAssignedByCaller(field.Member, link);

    // The last assignment of a field in the first phase, or its initializer.
    private static PhaseOneAssignment? FindLastAssignment(List<PhaseOneAssignment> assignmentList, InstanceField field)
        => assignmentList.LastOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Field.Member, field.Member)) ??
           (field.Initializer is EqualsValueClauseSyntax Initializer ? new(field, Initializer.Value, Parameter: null, field.Identifier, Initializer) : null);

    // Whether another constructor, which calls this one, assigns the field in its first phase, which is executed before the body methods.
    private bool IsAssignedByCaller(ISymbol member, ConstructorLink link)
        => GuardedState.GetTypeAndDerivedTypes(link.Class)
                       .SelectMany(p => p.InstanceConstructors)
                       .Where(p => !p.DeclaringSyntaxReferences.IsEmpty && !SymbolEqualityComparer.Default.Equals(p, link.Constructor))
                       .Select(chains.GetChain)
                       .Where(p => SymbolEqualityComparer.Default.Equals(p[^1].Constructor.OriginalDefinition, link.Constructor))
                       .SelectMany(p => p.Take(p.Count - 1))
                       .SelectMany(p => chains.GetPhaseOneAssignments(p, out _))
                       .Any(p => SymbolEqualityComparer.Default.Equals(p.Field.Member, member));

    // The code translated in the first phase: the initializers of the fields, the arguments of the constructor initializers, the values of the phase one
    // assignments, whose targets are not checked, and the argument guards.
    private List<SyntaxNode> GetFirstPhaseNodes(List<ConstructorLink> chain)
    {
        List<SyntaxNode> NodeList = [];

        foreach (ConstructorLink Link in chain)
        {
            List<PhaseOneAssignment> AssignmentList = chains.GetPhaseOneAssignments(Link, out _);
            HashSet<SyntaxNode> AssignmentSet = [.. AssignmentList.Select(p => p.Statement)];

            if (!Link.CallsThis)
                NodeList.AddRange(DeclarationRules.GetInstanceFields(Link.Class).Select(p => p.Initializer?.Value).OfType<SyntaxNode>());

            if (Link.InitializerSyntax is SyntaxNode Initializer)
                NodeList.Add(Initializer);

            NodeList.AddRange(AssignmentList.Select(p => p.Value).OfType<SyntaxNode>());
            NodeList.AddRange(GetFirstPhaseStatements(Link).Where(p => !AssignmentSet.Contains(p)));
        }

        return NodeList;
    }

    // Each field without default value must be assigned in the first phase, and each readonly field at most once.
    private void CheckChainAssignments(List<ConstructorLink> chain)
    {
        Dictionary<ISymbol, int> CountTable = CountAssignments(chain);

        foreach (INamedTypeSymbol Class in chain.Select(p => p.Class).Distinct(SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>())
            foreach (InstanceField Field in DeclarationRules.GetInstanceFields(Class))
                CheckAssignmentCount(chain[0].Constructor, Field, GetCount(CountTable, Field.Member));
    }

    // The number of assignments of each field in the first phase of the constructors.
    private Dictionary<ISymbol, int> CountAssignments(List<ConstructorLink> chain)
    {
        Dictionary<ISymbol, int> CountTable = new(SymbolEqualityComparer.Default);

        foreach (ConstructorLink Link in chain)
        {
            if (!Link.CallsThis)
                foreach (InstanceField Field in DeclarationRules.GetInstanceFields(Link.Class).Where(p => p.Initializer is not null || (p.Member is IParameterSymbol && Link.Primary is not null)))
                    CountTable[Field.Member] = GetCount(CountTable, Field.Member) + 1;

            foreach (PhaseOneAssignment Assignment in chains.GetPhaseOneAssignments(Link, out _))
                CountTable[Assignment.Field.Member] = GetCount(CountTable, Assignment.Field.Member) + 1;
        }

        return CountTable;
    }

    private void CheckAssignmentCount(IMethodSymbol constructor, InstanceField field, int count)
    {
        if (count == 0 && !defaults.HasDefault(field.Type) && !field.IsRequired)
            throw UnsupportedException.Create(UnsupportedCode.FieldNotInitialized, $"The field {field.Member.Name} has no default value, and is not assigned in the first phase of the constructor {constructor.ToDisplayString()}.", field.Identifier.GetLocation());

        if (count > 1 && field.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignedTwice, $"The readonly field {field.Member.Name} is assigned more than once in the first phase of the constructor {constructor.ToDisplayString()}.", field.Identifier.GetLocation());
    }

    // For each class of the chain, once, its fields that have a default value and are not readonly get it.
    private void WriteDefaults(DafnyWriter writer, List<ConstructorLink> chain)
    {
        foreach (INamedTypeSymbol Class in chain.Select(p => p.Class).Distinct(SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>())
            foreach (InstanceField Field in DeclarationRules.GetInstanceFields(Class).Where(p => !p.IsReadOnly && defaults.HasDefault(p.Type)))
                WriteDefaultAssignment(writer, Field);
    }

    // The members of initSet are assigned from the parameters of an initializer constructor: their initializers and phase one assignments are only evaluated.
    // The argument guards of the first phase are written as statements, between the phase one assignments.
    private void WriteInitialization(BodyContext context, List<ConstructorLink> chain, HashSet<ISymbol> initSet)
    {
        DafnyWriter Writer = context.Writer;

        for (int i = 0; i < chain.Count; i++)
        {
            ConstructorLink Link = chain[i];

            if (!Link.CallsThis)
                WriteFieldInitializers(Writer, Link, chain, initSet);

            if (i + 1 < chain.Count)
                WriteNextParameters(Writer, Link, chain[i + 1].Constructor, chain[i + 1].Constructor.Parameters);
            else if (redeclarations.GetBaseConstructor(Link) is IMethodSymbol BaseConstructor)
                WriteNextParameters(Writer, Link, BaseConstructor, redeclarations.GetUsedParameters(BaseConstructor));
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            List<PhaseOneAssignment> AssignmentList = chains.GetPhaseOneAssignments(chain[i], out _);

            // The assignments of a primary constructor are not statements of a body.
            if (chain[i].Primary is not null)
            {
                foreach (PhaseOneAssignment Assignment in AssignmentList)
                    WritePhaseOneAssignment(Writer, Assignment, isEvaluatedOnly: initSet.Contains(Assignment.Field.Member));

                continue;
            }

            foreach (StatementSyntax Statement in GetFirstPhaseStatements(chain[i]))
            {
                if (AssignmentList.FirstOrDefault(p => p.Statement == Statement) is PhaseOneAssignment Assignment)
                    WritePhaseOneAssignment(Writer, Assignment, isEvaluatedOnly: initSet.Contains(Assignment.Field.Member));
                else
                    recovery.RecoverStatement(context, () => statements.WriteStatement(context, Statement));
            }
        }
    }

    // The body methods are called from the last constructor of the chain to the first, after the redeclaration of the framework constructor that the last one
    // calls, if it has clauses.
    private void WriteBodyCalls(DafnyWriter writer, List<ConstructorLink> chain)
    {
        redeclarations.WriteBaseConstructorCall(writer, chain[^1]);

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            IMethodSymbol Constructor = chain[i].Constructor;
            Counterpart CallCounterpart = i == 0 ? CounterpartRules.GetConstructorCounterpart(chain[0]) :
                                          chain[i - 1].Syntax?.Initializer is ConstructorInitializerSyntax Initializer ? Counterpart.Of(Initializer.ThisOrBaseKeyword) :
                                          chain[i - 1].InitializerSyntax is SyntaxNode PrimaryBase ? Counterpart.Of(PrimaryBase) :
                                          CounterpartRules.GetConstructorCounterpart(chain[i - 1]);
            string BodyName = names.GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(Constructor), Constructor.ContainingType.Name, DeclarationRules.GetLocation(Constructor));

            writer.WriteText("this.", CallCounterpart);
            writer.Write(BodyName, CallCounterpart);
            writer.WriteText($"({string.Join(", ", Constructor.Parameters.Select(names.GetParameterName))});", CallCounterpart);
            writer.WriteLine();
        }
    }

    private static int GetCount(Dictionary<ISymbol, int> countTable, ISymbol member)
        => countTable.TryGetValue(member, out int Count) ? Count : 0;

    // The fields of the captured parameters of a primary constructor, then the initializers of the fields of the class, in order, and the default value of a readonly
    // field that nothing else assigns in the chain.
    private void WriteFieldInitializers(DafnyWriter writer, ConstructorLink link, List<ConstructorLink> chain, HashSet<ISymbol> initSet)
    {
        HashSet<ISymbol> PhaseOneSet = new(chain.Where(p => p.Class.Equals(link.Class, SymbolEqualityComparer.Default)).SelectMany(p => chains.GetPhaseOneAssignments(p, out _)).Select(p => p.Field.Member), SymbolEqualityComparer.Default);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(link.Class);

        if (link.Primary is TypeDeclarationSyntax Primary)
            WriteCapturedParameters(writer, FieldList, Primary);

        foreach (InstanceField Field in FieldList.Where(p => p.Member is not IParameterSymbol))
        {
            if (Field.Initializer is EqualsValueClauseSyntax Initializer)
                WriteInitializer(writer, Field, Initializer, isEvaluatedOnly: initSet.Contains(Field.Member));
            else if (Field.IsReadOnly && !PhaseOneSet.Contains(Field.Member) && !initSet.Contains(Field.Member) && defaults.HasDefault(Field.Type))
                WriteDefaultAssignment(writer, Field);
        }
    }

    private void WriteCapturedParameters(DafnyWriter writer, List<InstanceField> fieldList, TypeDeclarationSyntax primary)
    {
        foreach (InstanceField Field in fieldList)
            if (Field.Member is IParameterSymbol Captured)
                WritePhaseOneAssignment(writer, new(Field, Value: null, Captured, Field.Identifier, Field.Identifier.Parent ?? primary));
    }

    private void WriteInitializer(DafnyWriter writer, InstanceField field, EqualsValueClauseSyntax initializer, bool isEvaluatedOnly)
    {
        Counterpart InitializerCounterpart = Counterpart.Of(initializer);
        DafnyWriter Value = hoister.TranslateExpression(initializer.Value);

        WriteTarget(writer, field, InitializerCounterpart, isEvaluatedOnly);
        writer.WriteText(" := ", InitializerCounterpart);
        writer.Append(Value);
        writer.Write(";", InitializerCounterpart);
        writer.WriteLine();
    }

    private void WriteTarget(DafnyWriter writer, InstanceField field, Counterpart counterpart, bool isEvaluatedOnly)
    {
        if (isEvaluatedOnly)
            fieldDeclarations.WriteDiscard(writer, field, counterpart);
        else
            writer.Write(names.GetFieldName(field.Member), counterpart);
    }

    // The parameters of the next constructor are declared as variables, with the arguments of the initializer of the current one: the values of named
    // arguments, omitted optional arguments and params arrays are those of the call, as given by the semantic model. The arguments are evaluated in the order
    // of the source, and their hoisted parts are written first. Only the given parameters are declared, and the arguments of the other ones are ignored.
    private void WriteNextParameters(DafnyWriter writer, ConstructorLink link, IMethodSymbol next, IEnumerable<IParameterSymbol> parameters)
    {
        HashSet<int> OrdinalSet = [.. parameters.Select(p => p.Ordinal)];

        if (OrdinalSet.Count == 0 || link.InitializerSyntax is not SyntaxNode Initializer)
            return;

        BodyContext Context = hoister.GetCurrentBody(sources.GetOperation<IOperation>(Initializer));
        IInvocationOperation Call = sources.GetOperation<IInvocationOperation>(Initializer);
        List<IArgumentOperation> ArgumentList = [.. Call.Arguments.Where(p => OrdinalSet.Contains(p.Parameter?.Ordinal ?? 0))];
        List<int> OrdinalList = [.. ArgumentList.Select(p => p.Parameter?.Ordinal ?? 0)];
        bool IsInOrder = OrdinalList.SequenceEqual(OrdinalList.OrderBy(p => p));
        Dictionary<int, (DafnyWriter Value, SyntaxNode Syntax)> ValueTable = [];

        // Arguments written out of the order of the parameters have their calls hoisted, so that they are evaluated in the order of the source.
        foreach (IArgumentOperation Argument in ArgumentList)
            ValueTable[Argument.Parameter?.Ordinal ?? 0] = (hoister.TranslateValue(Context, Argument.Value, isDirect: IsInOrder), Argument.ArgumentKind == ArgumentKind.Explicit ? Argument.Syntax : Initializer);

        foreach (IParameterSymbol Parameter in next.Parameters.Where(p => OrdinalSet.Contains(p.Ordinal)))
        {
            (DafnyWriter Value, SyntaxNode Syntax) = ValueTable[Parameter.Ordinal];
            Counterpart ArgumentCounterpart = Counterpart.Of(Syntax);

            writer.WriteText("var ", ArgumentCounterpart);
            writer.Write(names.GetParameterName(Parameter), ArgumentCounterpart);
            writer.Write(":", ArgumentCounterpart);
            writer.WriteSpace();
            types.WriteType(writer, Parameter.Type, ArgumentCounterpart, Syntax.GetLocation());
            writer.WriteText(" := ", ArgumentCounterpart);
            writer.Append(Value);
            writer.Write(";", ArgumentCounterpart);
            writer.WriteLine();
        }
    }

    // <<#field>> := <<value>>;, or var _ := <<value>>; for a member assigned from a parameter of an initializer constructor, preceded by the asserts of the
    // preconditions of the accessor that the assignment bypasses.
    private void WritePhaseOneAssignment(DafnyWriter writer, PhaseOneAssignment assignment, bool isEvaluatedOnly = false)
    {
        Counterpart StatementCounterpart = Counterpart.Of(assignment.Statement);
        DafnyWriter Assigned = new();
        DafnyWriter Value = new();

        WriteAssignedValue(Assigned, assignment);
        contracts.WriteBypassedAsserts(writer, assignment.Field.Member, Assigned);
        normalizations.WriteNormalizedValue(Value, assignment.Field.Member, p => p.Append(Assigned));
        WriteTarget(writer, assignment.Field, Counterpart.Of(assignment.Target), isEvaluatedOnly);
        writer.WriteText(" := ", StatementCounterpart);
        writer.Append(Value);
        writer.Write(";", StatementCounterpart);
        writer.WriteLine();
    }

    // The leading statements of a constructor that are written in the first phase, in their order: its phase one assignments and its argument guards.
    private List<StatementSyntax> GetFirstPhaseStatements(ConstructorLink link)
    {
        _ = chains.GetPhaseOneAssignments(link, out List<StatementSyntax> RemainingStatements);
        HashSet<StatementSyntax> RemainingSet = [.. RemainingStatements];

        return link.Syntax?.Body is BlockSyntax Body ? [.. Body.Statements.Where(p => !RemainingSet.Contains(p))] : [];
    }

    // The value of a fact is a constant, or a parameter of the constructor.
    private bool IsFactValue(PhaseOneAssignment assignment, IMethodSymbol constructor)
        => assignment.Value is not ExpressionSyntax Value
            ? assignment.Parameter is not null
            : IsConstantOrParameter(Value) &&
              (sources.GetSemanticModel(Value.SyntaxTree).GetSymbolInfo(Value).Symbol is not IParameterSymbol Parameter || Parameter.ContainingSymbol.Equals(constructor, SymbolEqualityComparer.Default));

    // Dafny cannot compare values of an arrow type, nor tuples that contain them.
    private static bool SupportsEquality(ITypeSymbol type)
        => type.TypeKind != TypeKind.Delegate && (type is not INamedTypeSymbol { IsTupleType: true } Tuple || Tuple.TupleElements.All(p => SupportsEquality(p.Type)));

    private void WriteDefaultAssignment(DafnyWriter writer, InstanceField field)
    {
        Counterpart FieldCounterpart = Counterpart.Of(field.Identifier);

        writer.Write(names.GetFieldName(field.Member), FieldCounterpart);
        writer.WriteText(" := ", FieldCounterpart);
        defaults.WriteDefault(writer, field.Type, FieldCounterpart);
        writer.Write(";", FieldCounterpart);
        writer.WriteLine();
    }

    private bool IsConstantOrParameter(ExpressionSyntax expression)
    {
        SemanticModel Model = sources.GetSemanticModel(expression.SyntaxTree);

        return Model.GetConstantValue(expression).HasValue ||
               (expression is IdentifierNameSyntax && Model.GetSymbolInfo(expression).Symbol is IParameterSymbol);
    }
}
