namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Decides which methods are read-only: they cannot change the collection given to a sequence parameter while they read it (see the Read-Only Methods section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
internal sealed class ReadOnlyMethodRules(FrameworkDescription framework, SourceCompilations sources, ExcludedCode excluded, DafnyNames names, MemberResolver members, MethodAnalysis analysis)
{
    private readonly UserCodeRules UserCode = new();

    private readonly Dictionary<(string Id, bool IsAssigningFields), string?> CauseTable = [];

    private readonly HashSet<string> InProgressSet = [];

    /// <summary>
    /// Finds the reason why a method can change a collection while it reads it.
    /// </summary>
    /// <param name="method">The method, the constructor, or the <see langword="get"/> accessor of an extension block, as called.</param>
    /// <param name="isAssigningFields">Whether the method can assign fields: the elements of the collection cannot depend on one.</param>
    /// <returns>The reason, such as <c>Run calls Log(item)</c>, or <see langword="null"/> if the method is read-only.</returns>
    public string? FindCause(IMethodSymbol method, bool isAssigningFields)
    {
        string Name = GetName(method);

        if (analysis.GetMethodSource(method) is not IMethodSymbol Source)
            return $"the code of {Name} is not known";

        (string Id, bool IsAssigningFields) Key = ($"{Source.ContainingAssembly?.Name}/{Source.ContainingType.GetDocumentationCommentId()}/{Identifiers.GetMemberId(Source)}", isAssigningFields);

        if (CauseTable.TryGetValue(Key, out string? Known))
            return Known;

        // The methods that call each other are read-only if none of them has another reason not to be.
        if (!InProgressSet.Add(Key.Id))
            return null;

        string? Cause;

        try
        {
            Cause = FindMethodCause(Source, isAssigningFields) is string Reason ? $"{Name} {Reason}" : null;
        }
        finally
        {
            _ = InProgressSet.Remove(Key.Id);
        }

        if (Cause is not null || InProgressSet.Count == 0)
            CauseTable[Key] = Cause;

        return Cause;
    }

    private static string GetName(IMethodSymbol method)
        => method.MethodKind == MethodKind.Constructor ? $"the constructor of {method.ContainingType.Name}" : method.AssociatedSymbol?.Name ?? method.Name;

    private string? FindMethodCause(IMethodSymbol method, bool isAssigningFields)
    {
        bool IsPure = method.MethodKind == MethodKind.PropertyGet ? analysis.IsPureGetterRead(method) : analysis.IsPureMethod(method);

        if (!IsPure && FindShapeCause(method) is string ShapeCause)
            return ShapeCause;

        List<IOperation> PartList = GetParts(method);

        if (FindKeptSequence(PartList) is IOperation Kept)
            return $"uses a sequence parameter in {Kept.Syntax}";

        if (IsPure)
            return PartList.SelectMany(p => p.DescendantsAndSelf()).Select(FindCalleeCause).FirstOrDefault(p => p is not null) is string CalleeCause ? $"calls a method that is not read-only: {CalleeCause}" : null;

        ReadOnlyBodyRules Body = new(framework, sources, excluded, members, analysis, UserCode, method, PartList, isAssigningFields, FindCalleeCause);

        return Body.FindCause();
    }

    private string? FindShapeCause(IMethodSymbol method)
    {
        bool IsReplaceable = method.IsVirtual || method.IsAbstract || method.IsOverride;

        return IsReplaceable ? "can be overridden, or is an override" :
               method.MethodKind != MethodKind.Constructor && !names.GetRootMethod(method).Equals(method, SymbolEqualityComparer.Default) ? "implements a method of an interface" :
               excluded.IsExcludedMember(method) ? "is generated or unverified" :
               method.IsAsync ? "is async" :
               null;
    }

    // The body of a method. That of a primary constructor is the initializers of its type and the arguments of the base class.
    private List<IOperation> GetParts(IMethodSymbol method)
    {
        List<IOperation> PartList = [];

        foreach (SyntaxNode Declaration in (method.PartialImplementationPart ?? method).DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            if (Declaration is TypeDeclarationSyntax)
                PartList.AddRange(GetInitializers(method.ContainingType));
            else if (sources.GetSemanticModel(Declaration.SyntaxTree).GetOperation(Declaration) is IOperation Operation)
                PartList.Add(Operation);
        }

        return PartList;
    }

    private IEnumerable<IOperation> GetInitializers(INamedTypeSymbol type)
        => DeclarationRules.GetInstanceFields(type).Select(p => p.Initializer?.Value)
                           .Concat(DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type).SelectMany(p => p.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>() ?? []).SelectMany(p => p.ArgumentList.Arguments).Select(p => p.Expression))
                           .OfType<ExpressionSyntax>()
                           .Select(sources.GetOperation<IOperation>);

    // A lambda, other than that of a LINQ call, that uses a sequence parameter, and can run after the method returns.
    private IOperation? FindKeptSequence(List<IOperation> partList)
        => partList.SelectMany(p => p.DescendantsAndSelf())
                   .OfType<IAnonymousFunctionOperation>()
                   .FirstOrDefault(p => !LinqRules.IsLinqLambda(p.Syntax, sources.GetSemanticModel(p.Syntax.SyntaxTree)) && p.Descendants().OfType<IParameterReferenceOperation>().Any(q => analysis.IsSequenceParameter(q.Parameter)));

    // The reason why a call that passes a sequence parameter is not that of a read-only method. A function receives the elements, but can keep them in a lambda.
    private string? FindCalleeCause(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation when Invocation.Arguments.Any(p => IsSequenceArgument(p.Parameter)) || IsSequenceArgument(GetReceiverParameter(Invocation.TargetMethod)) => FindCause(Invocation.TargetMethod, isAssigningFields: true),
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } when IsSequenceArgument(GetReceiverParameter(Getter)) => FindCause(Getter, isAssigningFields: true),
            _ => null,
        };

    private bool IsSequenceArgument(IParameterSymbol? parameter)
        => parameter is not null && analysis.IsSequenceParameter(parameter.OriginalDefinition);

    private static IParameterSymbol? GetReceiverParameter(IMethodSymbol method)
        => method is { IsStatic: false, ContainingType: { IsExtension: true, ExtensionParameter: IParameterSymbol Receiver } } ? Receiver : null;
}
