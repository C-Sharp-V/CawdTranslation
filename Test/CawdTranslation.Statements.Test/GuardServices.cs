namespace CSharpV.Cawd.Translation.Statements.Test;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;

// The services that the writer of guards needs. The value of an expression is its C# text, so that the tests depend only on the writer of guards.
internal sealed class GuardServices : IValueWriter, IDeclarationGenerator, IDisposable
{
    public GuardServices(Compilation compilation)
    {
        FrameworkDescription Framework = TestFramework.CreateDescription();
        TranslationState State = new();
        ExcludedCode Excluded = new();
        Sources = new([compilation]);
        Names = new(Framework);
        ExternalTypes Externals = new(Framework, Sources, isBuildingFramework: false);
        DependencyTracker Dependencies = new(Sources, new TranslationProgress(null));
        MemberResolver Members = new(Framework, Sources, Externals, Excluded, this);
        ContractConditions Conditions = new(Sources, new ErrorRecovery());
        MethodAnalysis Analysis = new(Framework, Sources, Externals, Excluded, Names, new CatalogContracts(Framework, Sources, Externals), Conditions, Members, State);
        TypeWriter Types = new(new TranslatorOptions(), Framework, Sources, Names, Analysis, new InvariantConditions(Sources, Analysis, Conditions), Dependencies);
        CallParts Parts = new(Framework, Names, Members, Types, Dependencies);
        ValueHoister Hoister = new(Sources, Names, Members, Analysis, Types, new BoxedVariables(Sources), State, this);

        Guards = new(Framework, Sources, Names, Hoister, Parts, new EqualityWriter(Framework, Analysis, Parts, this));
    }

    private readonly DafnyNames Names;

    public SourceCompilations Sources { get; }

    public GuardWriter Guards { get; }

    public void WriteValue(DafnyWriter writer, IOperation operation)
        => writer.Write(operation.Syntax.ToString(), Counterpart.Approximate);

    public Unsupported? GetGenerationFailure(IMethodSymbol method)
        => null;

    public void Dispose()
        => Names.Dispose();
}
