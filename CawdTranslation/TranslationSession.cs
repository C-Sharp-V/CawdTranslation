namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;

/// <summary>
/// Performs one translation: translates the listed symbols and their dependencies, names their identifiers, and collects the Dafny files.
/// </summary>
internal sealed partial class TranslationSession : IDeclarationGenerator, IDisposable, IValueWriter
{
    #region Init
    /// <summary>
    /// Initializes a new instance of the <see cref="TranslationSession"/> class.
    /// </summary>
    /// <param name="options">The options of the translation.</param>
    /// <param name="framework">The description of the CAWD framework.</param>
    /// <param name="compilations">The compilations whose code can be translated.</param>
    /// <param name="isBuildingFramework">Whether the session generates the declarations of the framework for the framework builder, in which case a .NET assembly is never an external assembly.</param>
    /// <param name="references">The compilation of the reference assemblies when the framework is built, where the conditions of the catalog are bound, or <see langword="null"/>.</param>
    public TranslationSession(TranslatorOptions options, FrameworkDescription framework, ImmutableArray<Compilation> compilations, bool isBuildingFramework = false, Compilation? references = null)
    {
        Framework = framework;
        Sources = new(compilations, references);
        Progress = new(options.Heartbeat);
        Dependencies = new(Sources, Progress);
        Names = new(framework);
        Externals = new(framework, Sources, isBuildingFramework);
        Catalog = new(framework, Sources, Externals);
        Conditions = new(Sources, Recovery);
        Members = new(framework, Sources, Externals, Excluded, this);
        Analysis = new(framework, Sources, Externals, Excluded, Names, Catalog, Conditions, Members, State);
        Invariants = new(Sources, Analysis, Conditions);
        Types = new(options, framework, Sources, Names, Analysis, Invariants, Dependencies);
        Boxed = new(Sources);
        Hoister = new(Sources, Names, Members, Analysis, Types, Boxed, State, this);
        Defaults = new(framework, Externals, Excluded, Names, Types, Dependencies);
        Conversions = new(framework, Names, Invariants, Types, Dependencies);
        Parts = new(framework, Names, Members, Types, Dependencies);
        Equalities = new(framework, Analysis, Parts, this);
        TypeParameters = new(framework, Names, Invariants, Types);
        FloatingPoint = new(Types, Recovery, this);
        Decimals = new(Types, Recovery, this);
        Tuples = new(Sources, Names, Types, Hoister, Conversions, Equalities, this);
        Patterns = new(Names, Members, Analysis, Hoister, Conversions, Equalities, Tuples, this);
        Guards = new(framework, Sources, Names, Hoister, Parts, Equalities);
        CatalogConditions SharedConditions = new(Sources, Catalog);
        NamedCallRules NamedCalls = new(framework, Sources, SharedConditions);
        CallResultFacts ResultFacts = new(Types, NamedCalls);

        ReferenceCalls = new(Names, Analysis, Types, Boxed, Hoister, ResultFacts);
        CatalogClauses = new(framework, Externals, Names, SharedConditions, Analysis, Types, Recovery, Dependencies, State, isBuildingFramework, this);
        Tasks = new(Sources, Names, Analysis, Types, Hoister, Parts, CatalogClauses, this);
        TypeOfs = new(framework, Externals, Types, Recovery, Dependencies);
        Blocks = new(Sources, Types, Hoister, Conversions, this);
        Operators = new(Analysis, Types, Hoister, Conversions, Parts, FloatingPoint, Decimals, this);
        Nullables = new(Types, Hoister, Defaults, Equalities, Blocks, Operators, State, this);
        SwitchExpressions = new(Analysis, Types, Hoister, Recovery, Patterns, Blocks, this);
        Sequences = new(framework, Sources, Names, Analysis, Types, Hoister, Defaults, Equalities, State, new ReadOnlyMethodRules(framework, Sources, Excluded, Names, Members, Analysis), this);
        Arrays = new(framework, Names, Types, Hoister, Recovery, State, this);
        Spans = new(Sources, Names, Types, Hoister, Dependencies, Arrays, this);
        InterpolatedStrings = new(Equalities, Recovery, this);
        FrozenCollections = new(Hoister, Parts, Sequences);
        Captures = new(Sources, Analysis);
        InvariantClauses = new(Names, Invariants, Types, Recovery, State, TypeParameters, Captures, this);
        MutableInvariants = new(Sources, Names, Conditions, Analysis, Invariants, Types, State, TypeParameters, InvariantClauses);
        Fields = new(framework, Sources, Members, Names, Types, Hoister, Parts, Dependencies, State, Tuples, MutableInvariants, this);
        Contracts = new(Names, Conditions, Analysis, Parts, Recovery, Dependencies, State, Fields, InvariantClauses, MutableInvariants, Types, this);
        Normalizations = new(Sources, Analysis, State, this);
        AnnotationSignatures = new(framework, Members, Analysis, Conversions, Contracts);
        ParameterLists = new(Names, Analysis, Types);
        CopiedSequences = new(Analysis, Conversions, Recovery, Sequences, this);
        ArgumentLists = new(Analysis, Types, Hoister, Conversions, Recovery, State, Sequences, CopiedSequences, this);
        ExternalValues = new(framework, Types);
        MethodCalls = new(Names, Members, Analysis, Types, Hoister, Parts, ReferenceCalls, Nullables, Arrays, Captures, Fields, AnnotationSignatures, ArgumentLists, MutableInvariants, ResultFacts, this);
        Targets = new(Names, Members, Analysis, Boxed, Hoister, Parts, Arrays, Fields, AnnotationSignatures, ArgumentLists, Contracts, MutableInvariants, this);
        Collections = new(framework, Names, Members, Analysis, Types, Hoister, Parts, Dependencies, Sequences, CopiedSequences, Arrays, Spans, ArgumentLists, this);
        InitializerConstructors = new(Sources, Excluded, Defaults);
        ObjectInitializers = new(Sources, Excluded, Names, Members, Analysis, Types, Hoister, Defaults, Parts, Dependencies, Normalizations, ArgumentLists, MethodCalls, Targets, Collections, InitializerConstructors, this);
        Invocations = new(framework, Sources, Externals, Names, Members, Analysis, Types, Hoister, Defaults, Parts, Equalities, Dependencies, ReferenceCalls, Tasks, Operators, Nullables, FrozenCollections, ArgumentLists, ExternalValues, MethodCalls, Collections, ObjectInitializers, this);
        WithExpressions = new(Sources, Externals, Excluded, Names, Conditions, Members, Types, Hoister, Dependencies, Arrays, Contracts, Normalizations, Targets, MutableInvariants, this);
        ConditionalAccesses = new(Types, Hoister, this);
        Assignments = new(Sources, Conditions, Analysis, Types, Hoister, Conversions, Equalities, Tuples, Guards, Operators, Fields, Contracts, Targets, ConditionalAccesses, State);
        TimeLimits = new(new TimeLimitRules(framework, Sources, Excluded, Analysis), Names, Parts, State, this);
        Statements = new(Sources, Names, Members, Analysis, Invariants, Types, Boxed, Hoister, Conversions, Parts, Recovery, Dependencies, State, Tuples, Patterns, Tasks, Blocks, Sequences, Arrays, Assignments, TimeLimits);
        Closures = new(Sources, Names, Members, Analysis, Types, Boxed, Hoister, Parts, Recovery, State, TypeParameters, Assignments, Statements, MutableInvariants, this);
        Lambdas = new(Sources, Names, Analysis, Types, Parts, State, ParameterLists, ArgumentLists, Closures, this);
        NamedCallWriter NamedCallWriters = new(Sources, Conditions, SharedConditions, Analysis, NamedCalls, ResultFacts, ArgumentLists, this);

        Proofs = new(Analysis, Sequences, new(Types, Sequences, this), new(Analysis, Types, Sequences, Dependencies, State, this), NamedCallWriters, State, this);
        ObjectFacts = new(Sources, Conditions, Types, Sequences, Contracts, new ReceiverChangeRules(Sources, Analysis), NamedCallWriters);
        Expressions = new(Names, Analysis, Invariants, Boxed, Hoister, Defaults, Conversions, Equalities, Recovery, State, FloatingPoint, Decimals, Tuples, Patterns, Tasks, TypeOfs, Blocks, Operators, Nullables, SwitchExpressions, Arrays, Spans, InterpolatedStrings, Fields, Contracts, MethodCalls, Collections, Invocations, WithExpressions, ConditionalAccesses, Lambdas, TimeLimits, Proofs, this);
        MethodParts = new(Sources, Names, Analysis, Types, State, TypeParameters, Captures, Contracts, ParameterLists, Statements, MutableInvariants, ObjectFacts, Progress);
        Functions = new(Names, Conditions, Analysis, Types, State, Contracts, Guards, NamedCallWriters, this);
        Dispatchers = new(Names, ParameterLists, MethodParts, Functions);
        FieldDeclarations = new(Names, Types);
        StaticState = new(Names, Analysis, Types, Hoister, Defaults, Fields, new StaticInitialization(Sources, Conditions, Analysis), MethodParts, Functions, MutableInvariants, FieldDeclarations, Contracts);
        Properties = new(Names, Conditions, Analysis, Normalizations, AnnotationSignatures, MethodParts, Functions, Dispatchers, MutableInvariants, StaticState);
        Methods = new(Names, Analysis, Contracts, AnnotationSignatures, ParameterLists, MethodParts, Functions, Dispatchers);
        Chains = new(framework, Sources, Defaults);
        Redeclarations = new(framework, Sources, Excluded, Names, Catalog, Types, Recovery, ParameterLists, MethodParts, Chains);
        Constructors = new(Sources, Names, Types, Hoister, Defaults, Recovery, InvariantClauses, MutableInvariants, Contracts, Normalizations, ParameterLists, InitializerConstructors, Statements, MethodParts, Chains, Redeclarations, FieldDeclarations);
        GeneratedDeclarations = new(framework, Externals, Excluded, Names, Catalog, Analysis, Types, Recovery, Dependencies, Contracts, MethodParts, CatalogClauses);
        ExternalDeclarations = new(framework, Externals, Names, Members, Types, FileList, GeneratedDeclarations);
        FrameworkTypes = new(framework, Names, GeneratedDeclarations);
        ExtensionBlocks = new(Sources, Excluded, Members, Names, Analysis, Recovery, TypeParameters, Contracts, ParameterLists, MethodParts, Functions, Properties, GeneratedDeclarations);
        BaseTypes = new(framework, Sources, Members, Types);
        Records = new(Names, Analysis, Invariants, Types, Equalities, State, Functions, this);
        TypeMembers = new(framework, Sources, Excluded, Members, Invariants, Recovery, Progress, Properties, Methods, ExtensionBlocks, GeneratedDeclarations);
        UntranslatedWrites = new(Sources, Excluded, Invariants);
        Enums = new(Names, Types, FileList);
        Interfaces = new(Names, Invariants, Recovery, TypeParameters, FileList, BaseTypes, TypeMembers);
        Classes = new(framework, Externals, Excluded, Names, Types, Recovery, TypeParameters, InvariantClauses, MutableInvariants, UntranslatedWrites, InitializerConstructors, Closures, FieldDeclarations, StaticState, Properties, Redeclarations, Constructors, FileList, BaseTypes, Records, TypeMembers);
        Structures = new(Sources, Names, Invariants, Types, Hoister, Defaults, Parts, Recovery, TypeParameters, InvariantClauses, Contracts, ParameterLists, ArgumentLists, Closures, MethodParts, StaticState, Chains, Constructors, FileList, BaseTypes, Records, TypeMembers);
        Delegates = new(Names, TypeParameters, Closures, FileList);
        GeneratedTypes = new(Externals, Names, Members, FileList, GeneratedDeclarations, ExternalDeclarations, Enums);
    }
    #endregion

    private readonly List<DafnyFile> FileList = [];
    private readonly List<INamedTypeSymbol> DeclaredTypeList = [];
    private readonly HashSet<INamedTypeSymbol> HandledSet = new(SymbolEqualityComparer.Default);
    private readonly FrameworkDescription Framework;
    private readonly SourceCompilations Sources;
    private readonly ExcludedCode Excluded = new();
    private readonly ErrorRecovery Recovery = new();
    private readonly TranslationProgress Progress;
    private readonly DependencyTracker Dependencies;
    private readonly ContractConditions Conditions;
    private readonly MemberResolver Members;
    private readonly InvariantConditions Invariants;
    private readonly BoxedVariables Boxed;
    private readonly ValueHoister Hoister;
    private readonly DefaultValues Defaults;
    private readonly ConversionWriter Conversions;
    private readonly CallParts Parts;
    private readonly EqualityWriter Equalities;
    private readonly TypeParameterWriter TypeParameters;
    private readonly FloatingPointWriter FloatingPoint;
    private readonly DecimalWriter Decimals;
    private readonly TupleWriter Tuples;
    private readonly PatternWriter Patterns;
    private readonly GuardWriter Guards;
    private readonly ReferenceArgumentWriter ReferenceCalls;
    private readonly TaskWriter Tasks;
    private readonly TypeOfWriter TypeOfs;
    private readonly HoistedBlockWriter Blocks;
    private readonly OperatorWriter Operators;
    private readonly NullableWriter Nullables;
    private readonly SwitchExpressionWriter SwitchExpressions;
    private readonly SequenceWriter Sequences;
    private readonly ArrayWriter Arrays;
    private readonly SpanWriter Spans;
    private readonly InterpolatedStringWriter InterpolatedStrings;
    private readonly FrozenCollectionWriter FrozenCollections;
    private readonly LocalFunctionCaptures Captures;
    private readonly FieldWriter Fields;
    private readonly InvariantWriter InvariantClauses;
    private readonly MutableInvariantWriter MutableInvariants;
    private readonly ObjectFactWriter ObjectFacts;
    private readonly UntranslatedWrites UntranslatedWrites;
    private readonly ContractWriter Contracts;
    private readonly NormalizationWriter Normalizations;
    private readonly AnnotationSignatures AnnotationSignatures;
    private readonly ParameterWriter ParameterLists;
    private readonly ArgumentWriter ArgumentLists;
    private readonly ExternalValueWriter ExternalValues;
    private readonly MethodCallWriter MethodCalls;
    private readonly TargetWriter Targets;
    private readonly CollectionWriter Collections;
    private readonly InitializerConstructors InitializerConstructors;
    private readonly InitializerWriter ObjectInitializers;
    private readonly InvocationWriter Invocations;
    private readonly WithWriter WithExpressions;
    private readonly ConditionalAccessWriter ConditionalAccesses;
    private readonly AssignmentWriter Assignments;
    private readonly StatementWriter Statements;
    private readonly ClosureWriter Closures;
    private readonly LambdaWriter Lambdas;
    private readonly ExpressionWriter Expressions;
    private readonly MethodPartWriter MethodParts;
    private readonly FunctionWriter Functions;
    private readonly DispatcherWriter Dispatchers;
    private readonly FieldDeclarationWriter FieldDeclarations;
    private readonly CopiedSequenceWriter CopiedSequences;
    private readonly TimeLimitWriter TimeLimits;
    private readonly ProofWriter Proofs;
    private readonly StaticStateWriter StaticState;
    private readonly PropertyWriter Properties;
    private readonly MethodWriter Methods;
    private readonly ExtensionWriter ExtensionBlocks;
    private readonly ConstructorChains Chains;
    private readonly ConstructorWriter Constructors;
    private readonly CatalogClauseWriter CatalogClauses;
    private readonly GeneratedDeclarationWriter GeneratedDeclarations;
    private readonly ExternalTypeWriter ExternalDeclarations;
    private readonly BaseWriter BaseTypes;
    private readonly RecordWriter Records;
    private readonly TypeMemberWriter TypeMembers;
    private readonly EnumWriter Enums;
    private readonly InterfaceWriter Interfaces;
    private readonly ClassWriter Classes;
    private readonly StructureWriter Structures;
    private readonly DelegateWriter Delegates;
    private readonly GeneratedTypeWriter GeneratedTypes;
    private readonly TranslationState State = new();

    #region Properties
    /// <summary>
    /// Gets the names of the identifiers of the translation.
    /// </summary>
    public DafnyNames Names { get; }

    /// <summary>
    /// Gets the external types.
    /// </summary>
    public ExternalTypes Externals { get; }

    /// <summary>
    /// Gets the contracts of the methods declared in the framework.
    /// </summary>
    public CatalogContracts Catalog { get; }

    /// <summary>
    /// Gets the analysis of the methods and of their expressions.
    /// </summary>
    public MethodAnalysis Analysis { get; }

    /// <summary>
    /// Gets the generator of the declarations of the framework.
    /// </summary>
    public FrameworkTypeGenerator FrameworkTypes { get; }

    /// <summary>
    /// Gets the writer of the redeclarations of framework members.
    /// </summary>
    public RedeclarationWriter Redeclarations { get; }

    /// <summary>
    /// Gets the writer of types.
    /// </summary>
    public TypeWriter Types { get; }
    #endregion

    /// <summary>
    /// Translates symbols and their dependencies.
    /// </summary>
    /// <param name="symbols">The symbols to translate.</param>
    /// <returns>The result of the translation, with the unsupported features encountered if there are any.</returns>
    public TranslationResult Run(ReadOnlySpan<ISymbol> symbols)
    {
        Progress.Start(symbols);

        foreach (ISymbol Symbol in symbols)
        {
            _ = Recovery.RecoverSymbol(Symbol, () => TranslateListed(Symbol));
            TranslateDependencies();

            // A listed type that is not translated, such as an embedded type, is complete as well.
            if (Symbol is INamedTypeSymbol Listed)
                Progress.CompleteType(Listed.OriginalDefinition);
        }

        DeclareTypes();
        Progress.End();

        ImmutableArray<Unsupported> Features = Recovery.GetUnsupportedFeatures();
        TranslationStatus Status = Features.IsEmpty ? TranslationStatus.Success : TranslationStatus.Unsupported;

        return new TranslationResult { Status = Status, UnsupportedFeatures = Features, DafnyFiles = [.. FileList], IdentifiersHashTable = Names.ToImmutable(), TrustedAssemblies = Externals.TrustedAssemblies, UnverifiedSymbols = Excluded.UnverifiedSymbols };
    }

    /// <inheritdoc/>
    public void Dispose()
        => Names.Dispose();

    private void TranslateListed(ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol Embedded && DeclarationRules.IsEmbedded(Embedded))
            return;

        if (symbol is INamedTypeSymbol Listed)
            Excluded.CollectUnverifiedSymbols(Listed);

        // A generated or unverified type is declared only if translated code uses it, as a dependency.
        if (symbol is INamedTypeSymbol ListedType && Excluded.IsExcludedType(ListedType))
            return;

        if (symbol is INamedTypeSymbol External && Externals.IsExternalType(External.OriginalDefinition))
            ExternalDeclarations.AddListedType(External);

        Translate(symbol is INamedTypeSymbol Type ? Type.OriginalDefinition : throw SupportRules.UnsupportedKind(symbol));
    }

    private void TranslateDependencies()
    {
        while (Dependencies.TryTakeNext(out INamedTypeSymbol? Dependency))
        {
            INamedTypeSymbol Type = Dependency;

            _ = Recovery.RecoverSymbol(Type, () => Translate(Type));
        }
    }

    // The external and generated types are declared last, when the members that translated code uses are known. A declaration can use other members and types, in
    // its signatures and clauses, so all of them are written again until a pass finds nothing new.
    private void DeclareTypes()
    {
        while (true)
        {
            int UsedMemberCount = Names.UsedMemberCount;
            int TypeCount = DeclaredTypeList.Count;
            int FileCount = FileList.Count;

            foreach (INamedTypeSymbol Type in DeclaredTypeList)
                _ = Recovery.RecoverSymbol(Type, () => Declare(Type));

            List<DafnyFile> DeclarationList = FileList.GetRange(FileCount, FileList.Count - FileCount);

            FileList.RemoveRange(FileCount, DeclarationList.Count);
            TranslateDependencies();

            if (Names.UsedMemberCount == UsedMemberCount && DeclaredTypeList.Count == TypeCount)
            {
                FileList.AddRange(DeclarationList);
                return;
            }
        }
    }

    private void Declare(INamedTypeSymbol type)
    {
        if (Excluded.IsExcludedType(type))
            GeneratedTypes.TranslateGeneratedType(type);
        else
            ExternalDeclarations.TranslateExternalType(type);
    }

    private void Translate(INamedTypeSymbol type)
    {
        if (!HandledSet.Add(type))
            return;

        Progress.StartType(type);

        try
        {
            TranslateHandled(type);
        }
        finally
        {
            Progress.CompleteType(type);
        }
    }

    private void TranslateHandled(INamedTypeSymbol type)
    {
        // A type with the source of another compilation of the list, seen through a compilation reference, is translated as the type of that compilation.
        if (!type.DeclaringSyntaxReferences.IsEmpty && !Sources.IsOwnSource(type) && Sources.TryResolve(type, out INamedTypeSymbol? Own))
        {
            Translate(Own);
            return;
        }

        Excluded.CollectUnverifiedSymbols(type);

        if (Excluded.IsExcludedType(type))
        {
            DeclaredTypeList.Add(type);
            return;
        }

        if (type.DeclaringSyntaxReferences.IsEmpty)
        {
            TranslateWithoutSource(type);
            return;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            Enums.TranslateEnum(type);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Interfaces.TranslateInterface(type);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Classes.TranslateClass(type);
        }
        else if (type.TypeKind == TypeKind.Struct)
        {
            CheckStructure(type);
            Structures.TranslateStructure(type);
        }
        else if (type.TypeKind == TypeKind.Delegate)
        {
            Delegates.TranslateDelegate(type);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }
    }

    // A symbol with no source is resolved in another compilation of the list, then in the framework, then as an external type (see the Referenced Assemblies
    // section).
    private void TranslateWithoutSource(INamedTypeSymbol type)
    {
        if (Sources.TryResolve(type, out INamedTypeSymbol? Source))
        {
            Translate(Source);
            return;
        }

        if (Framework.TryGetType(type, out _))
            return;

        if (!Externals.IsExternalType(type))
            throw Externals.CreateUnresolvedTypeException(type, Location.None);

        DeclaredTypeList.Add(type);
    }

    private static void CheckStructure(INamedTypeSymbol type)
    {
        SupportRules.CheckUnion(type, DeclarationRules.GetLocation(type));

        if (type.TypeKind == TypeKind.Struct && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", DeclarationRules.GetLocation(type));
    }

    /// <inheritdoc cref="IDeclarationGenerator.GetGenerationFailure"/>
    public Unsupported? GetGenerationFailure(IMethodSymbol method)
        => GeneratedDeclarations.GetDeclarationFailure(method);

    /// <inheritdoc cref="IValueWriter.WriteValue"/>
    public void WriteValue(DafnyWriter writer, IOperation operation)
        => Expressions.WriteExpressionValue(writer, operation);
}
