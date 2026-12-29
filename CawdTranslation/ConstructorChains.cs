namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the constructors that a constructor calls, and the assignments of their first phase (see the Constructors section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="defaults">The default values of types.</param>
internal sealed class ConstructorChains(FrameworkDescription framework, SourceCompilations sources, DefaultValues defaults)
{
    /// <summary>
    /// Gets the link of a constructor in a chain.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <returns>The link.</returns>
    public static ConstructorLink GetLink(IMethodSymbol constructor)
    {
        List<SyntaxNode> SyntaxList = [.. constructor.DeclaringSyntaxReferences.Select(p => p.GetSyntax())];

        return new(constructor, SyntaxList.OfType<ConstructorDeclarationSyntax>().FirstOrDefault(), SyntaxList.OfType<TypeDeclarationSyntax>().FirstOrDefault());
    }

    /// <summary>
    /// Gets the chain of a constructor: the constructor, and each constructor that the previous one calls with its initializer, until a constructor that calls no constructor with source.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <returns>The chain.</returns>
    /// <remarks>
    /// K0 is the translated constructor, and each constructor of the chain calls the next one with its initializer, until a constructor that calls no constructor with source.
    /// </remarks>
    public List<ConstructorLink> GetChain(IMethodSymbol constructor)
    {
        List<ConstructorLink> Chain = [];

        for (IMethodSymbol? Current = constructor; Current is not null; Current = GetNextConstructor(Chain[^1]))
            Chain.Add(GetLink(Current));

        return Chain;
    }

    /// <summary>
    /// Gets the phase one assignments of a constructor: its leading statements that assign a field with a value that doesn't use <c>this</c> and contains no call, and the assignments of the positional parameters of a record.
    /// </summary>
    /// <param name="link">The link of the constructor.</param>
    /// <param name="remainingStatements">The statements that remain in the body.</param>
    /// <returns>The assignments.</returns>
    /// <remarks>
    /// The phase one assignments of a constructor are its leading statements that assign a phase one field, a readonly field or a field without default value,
    /// with a value that doesn't use this and contains no call, and, for a primary constructor, the assignments of the properties of the positional parameters
    /// of a record. The leading statements can also be argument guards, which move to the first phase with them. The other statements remain in the body.
    /// </remarks>
    public List<PhaseOneAssignment> GetPhaseOneAssignments(ConstructorLink link, out List<StatementSyntax> remainingStatements)
    {
        List<PhaseOneAssignment> AssignmentList = [];
        BlockSyntax? Body = link.Syntax?.Body;
        List<StatementSyntax> RemainingList = [];

        remainingStatements = RemainingList;

        if (link.Primary is TypeDeclarationSyntax Primary)
            return GetPositionalAssignments(link, Primary);

        if (Body is null)
            return AssignmentList;

        SemanticModel Model = sources.GetSemanticModel(Body.SyntaxTree);
        bool IsLeading = true;

        foreach (StatementSyntax Statement in Body.Statements)
        {
            if (IsLeading && GetLeadingAssignment(Statement, link, Model) is PhaseOneAssignment Assignment)
            {
                if (Assignment.Field.IsReadOnly || !defaults.HasDefault(Assignment.Field.Type))
                    AssignmentList.Add(Assignment);
                else
                    RemainingList.Add(Statement);
            }
            else if (IsLeading && IsLeadingGuard(Statement, Model))
            {
                // The guard is written in the first phase (see GetFirstPhaseStatements).
            }
            else
            {
                IsLeading = false;
                RemainingList.Add(Statement);
            }
        }

        return AssignmentList;
    }

    private IMethodSymbol? GetNextConstructor(ConstructorLink link)
    {
        SyntaxNode? Initializer = link.InitializerSyntax;

        if (link.CallsThis && Initializer is not null)
            return sources.GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol;

        INamedTypeSymbol? Base = link.Class.BaseType;

        // An empty initializer calls the parameterless constructor of a base class with source. The initializer of a class derived from a framework class is ignored.
        if (Base is null || Base.SpecialType == SpecialType.System_Object || link.Class.TypeKind == TypeKind.Struct || (Base.DeclaringSyntaxReferences.IsEmpty && framework.TryGetType(Base, out _)))
            return null;

        IMethodSymbol? Target = Initializer is not null
            ? sources.GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol
            : Base.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        return Target is null ? null : sources.ToSourceSymbol(Target);
    }

    // The assignments of the properties of a positional record from the parameters of its primary constructor.
    private static List<PhaseOneAssignment> GetPositionalAssignments(ConstructorLink link, TypeDeclarationSyntax primary)
    {
        List<PhaseOneAssignment> AssignmentList = [];
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(link.Class);

        foreach (ParameterSyntax Parameter in primary.ParameterList?.Parameters ?? default)
            if (DeclarationRules.GetPositionalProperty(link.Class, Parameter) is IPropertySymbol Property)
                AssignmentList.Add(new(FieldList.First(p => p.Member.Equals(Property, SymbolEqualityComparer.Default)), Value: null, link.Constructor.Parameters.First(p => p.Name == Parameter.Identifier.ValueText), Parameter.Identifier, Parameter));

        return AssignmentList;
    }

    private static PhaseOneAssignment? GetLeadingAssignment(StatementSyntax statement, ConstructorLink link, SemanticModel model)
    {
        if (statement is not ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } Assignment })
            return null;

        InstanceField? Field = FindAssignedField(Assignment.Left, link, model);

        return Field is not null && !UsesThisOrCalls(Assignment.Right, model) ? new(Field, Assignment.Right, Parameter: null, Assignment.Left.GetLastToken(), statement) : null;
    }

    // The field that an assignment of a member of this sets directly, or null.
    private static InstanceField? FindAssignedField(ExpressionSyntax target, ConstructorLink link, SemanticModel model)
    {
        bool IsTargetOfThis = target is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };

        return IsTargetOfThis && model.GetSymbolInfo(target).Symbol is ISymbol { IsStatic: false, Kind: SymbolKind.Field or SymbolKind.Property } Target && !IsOverridableProperty(Target)
            ? FindInstanceField(Target, link.Class)
            : null;
    }

    // An auto-property is assigned through its backing field only if its set accessor, if any, does nothing else.
    private static bool IsOverridableProperty(ISymbol target)
        => target is IPropertySymbol { SetMethod: IMethodSymbol Setter } && (Setter.IsVirtual || Setter.IsAbstract || Setter.IsOverride);

    private static bool UsesThisOrCalls(ExpressionSyntax expression, SemanticModel model)
        => expression.DescendantNodesAndSelf().Any(p => p is ThisExpressionSyntax or BaseExpressionSyntax or InvocationExpressionSyntax ||
            (p is IdentifierNameSyntax && model.GetSymbolInfo(p).Symbol is ISymbol { IsStatic: false } Symbol && Symbol.Kind is SymbolKind.Field or SymbolKind.Property or SymbolKind.Method));

    // An argument guard is a call of a throw helper, or an if statement without else whose branch is a throw statement. It can be a leading statement if it
    // doesn't use this, explicitly or implicitly, outside of the parts that have a constant value, such as nameof.
    private static bool IsLeadingGuard(StatementSyntax statement, SemanticModel model)
    {
        bool IsGuard = statement switch
        {
            ExpressionStatementSyntax { Expression: InvocationExpressionSyntax Invocation } => model.GetSymbolInfo(Invocation).Symbol is IMethodSymbol Method && GuardRules.IsArgumentGuard(Method),
            IfStatementSyntax { Else: null } If => GuardRules.GetGuardThrow(If.Statement) is not null,
            _ => false,
        };

        return IsGuard && model.GetOperation(statement) is IOperation Operation && !UsesThisOutsideConstants(Operation);
    }

    // The instance field of a field or an auto-property of the class or of one of its base classes.
    private static InstanceField? FindInstanceField(ISymbol member, INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            if (member.ContainingType.OriginalDefinition.Equals(Current.OriginalDefinition, SymbolEqualityComparer.Default))
                return DeclarationRules.GetInstanceFields(Current.OriginalDefinition).FirstOrDefault(p => p.Member.Equals(member.OriginalDefinition, SymbolEqualityComparer.Default));

        return null;
    }

    private static bool UsesThisOutsideConstants(IOperation operation)
        => !operation.ConstantValue.HasValue &&
           (operation is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } || operation.ChildOperations.Any(UsesThisOutsideConstants));
}
