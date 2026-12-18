namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;

// The services of the analysis of a compilation, with the test framework. The declaration of every member without source can be generated.
internal sealed class AnalysisServices : IDeclarationGenerator, IDisposable
{
    public AnalysisServices(Compilation compilation)
    {
        Framework = TestFramework.CreateDescription();
        Sources = new([compilation]);
        Names = new(Framework);
        Recovery = new();
        State = new();

        ExcludedCode Excluded = new();
        ExternalTypes Externals = new(Framework, Sources, isBuildingFramework: false);
        MemberResolver Members = new(Framework, Sources, Externals, Excluded, this);

        Analysis = new(Framework, Sources, Externals, Excluded, Names, new CatalogContracts(Framework, Sources, Externals), new ContractConditions(Sources, Recovery), Members, State);
    }

    public FrameworkDescription Framework { get; }

    public SourceCompilations Sources { get; }

    public DafnyNames Names { get; }

    public ErrorRecovery Recovery { get; }

    public TranslationState State { get; }

    public MethodAnalysis Analysis { get; }

    public Unsupported? GetGenerationFailure(IMethodSymbol method)
        => null;

    public void Dispose()
        => Names.Dispose();
}
