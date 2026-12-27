namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Decides which methods can throw (see the Throwing Methods section of the specification).
/// </content>
internal sealed partial class MethodAnalysis
{
    private readonly HashSet<IMethodSymbol> ThrowInProgressSet = new(SymbolEqualityComparer.Default);

    private bool IsThrowAnalysisTentative;

    private readonly Dictionary<IMethodSymbol, bool> ThrowTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a method of the compilation can throw (see the Throwing Methods section): the decision is made by its root method, which cannot throw if it has a <c>&lt;nothrow&gt;</c> tag, and can throw if it is abstract, declared in an interface or virtual; otherwise, by its body.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method can throw; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The method has several root methods.</exception>
    public bool CanThrow(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        return ThrowTable.TryGetValue(Method, out bool Cached) ? Cached :
               TryGetSpecialThrow(Method, out bool Special) || TryGetDeclaredThrow(Method, out Special) ? Remember(Method, Special) :
               AnalyzeThrow(Method);
    }

    // The methods whose rule doesn't depend on a declaration of the compilation.
    private bool TryGetSpecialThrow(IMethodSymbol method, out bool canThrow)
    {
        canThrow = false;

        // The Invoke method of a delegate type cannot throw, since a closure cannot (see the Closures section).
        if (method.MethodKind == MethodKind.DelegateInvoke && TypeRules.IsClosureType(method.ContainingType))
            return true;

        // ToFrozenDictionary throws for two equal keys, which a precondition cannot exclude, since the comparer is not known to Dafny.
        if (LinqRules.IsFrozenCreation(method))
        {
            canThrow = method.Name == LinqRules.ToFrozenDictionaryName;
            return true;
        }

        if (sources.IsOwnSource(method))
            return false;

        // A method of another compilation of the list is decided by its source, and a method declared in the framework by its contract.
        IMethodSymbol Resolved = members.ResolveMember(method, Location.None).OriginalDefinition;

        canThrow = Resolved.DeclaringSyntaxReferences.IsEmpty ? catalog.FrameworkMethodCanThrow(Resolved) : CanThrow(Resolved);
        return true;
    }

    // The methods of the compilation whose rule doesn't depend on their body.
    private bool TryGetDeclaredThrow(IMethodSymbol method, out bool canThrow)
    {
        IMethodSymbol Root = names.GetRootMethod(method);
        bool IsRoot = SymbolEqualityComparer.Default.Equals(Root, method);

        // A root method without source that is declared, in the framework, in an external type or in another compilation of the list, decides with its own rule, so
        // that the methods that override or implement it have its Dafny signature. A root method that the framework excludes doesn't constrain them.
        if (IsDeclaredWithoutSource(Root))
        {
            canThrow = CanThrow(Root);
            return true;
        }

        // A generated method can throw, unless it overrides or implements a method whose rule gives it its Dafny signature.
        if (excluded.IsGeneratedMember(method))
        {
            canThrow = IsRoot || CanThrow(Root);
            return true;
        }

        // An unverified method can throw unless it has the <nothrow> tag, with the same exception for a method that overrides or implements another.
        if (excluded.IsUnverifiedMember(method))
        {
            canThrow = IsRoot ? !HasNoThrowTag(method) : CanThrow(Root);
            return true;
        }

        // A pure method is a function, which cannot throw.
        bool IsNoThrow = HasNoThrowTag(Root) || IsPureMethod(method);

        canThrow = !IsNoThrow;
        return IsNoThrow || Root.IsAbstract || Root.ContainingType.TypeKind == TypeKind.Interface || Root.IsVirtual;
    }

    private bool IsDeclaredWithoutSource(IMethodSymbol root)
        => root.DeclaringSyntaxReferences.IsEmpty && (framework.IsDeclaredMethod(root) || members.IsDeclaredExternalMethod(root) || sources.TryResolve(root.ContainingType, out _));

    private bool AnalyzeThrow(IMethodSymbol method)
    {
        // A set of methods that call each other, and that have no other reason to throw, cannot throw: a method being analyzed is assumed not to throw,
        // and a result that relies on this assumption is not remembered, except for the method whose analysis started it.
        if (!ThrowInProgressSet.Add(method))
        {
            IsThrowAnalysisTentative = true;
            return false;
        }

        bool IsOutermost = ThrowInProgressSet.Count == 1;
        bool Result;

        // The analysis can be abandoned by an unsupported feature, and the translation then resumes.
        try
        {
            Result = BodyCanThrow(method);
        }
        catch (UnsupportedException)
        {
            if (IsOutermost)
                IsThrowAnalysisTentative = false;

            throw;
        }
        finally
        {
            _ = ThrowInProgressSet.Remove(method);
        }

        if (IsOutermost || !IsThrowAnalysisTentative)
            ThrowTable[method] = Result;

        if (IsOutermost)
            IsThrowAnalysisTentative = false;

        return Result;
    }

    // A property access calls its set accessor if it is assigned, its get accessor if it is read, and both for a compound assignment, an increment or a decrement.
    // A pure getter, a framework function and the members of arrays and nullable value types cannot throw.
    private bool PropertyAccessCanThrow(IPropertyReferenceOperation property)
    {
        IPropertySymbol Property = property.Property;

        if (MemberRules.IsArrayMember(Property) || MemberRules.IsNullableMember(Property) || TaskRules.IsTaskMember(Property))
            return false;

        bool IsAssigned = property.Parent is IAssignmentOperation Assignment && Assignment.Target == property;
        bool IsRead = !IsAssigned || property.Parent is ICompoundAssignmentOperation;
        bool IsWritten = IsAssigned || property.Parent is IIncrementOrDecrementOperation;

        return (IsRead && Property.GetMethod is IMethodSymbol Getter && !members.IsFrameworkFunction(Getter) && !IsPureGetterRead(Getter) && CanThrow(Getter)) ||
               (IsWritten && Property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter && !members.IsFrameworkFunction(Setter) && CanThrow(Setter));
    }

    /// <summary>
    /// Gets whether the body of a method can throw: it has a <see langword="throw"/> of an exception other than an argument exception, or calls a method that can throw.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the body can throw; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The body calls a member that is not supported.</exception>
    /// <remarks>
    /// A throw of an exception other than an argument exception, or a call of a method that can throw, makes the body throw.
    /// </remarks>
    public bool BodyCanThrow(IMethodSymbol method)
    {
        foreach (SyntaxNode Declaration in method.DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            SemanticModel Model = sources.GetSemanticModel(Declaration.SyntaxTree);

            // The bodies of local functions and lambdas are analyzed when they are called.
            if (Declaration.DescendantNodes(p => p == Declaration || p is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax) || LinqRules.IsLinqLambda(p, Model)).Any(p => NodeCanThrow(p, Model)))
                return true;
        }

        return false;
    }

    private bool NodeCanThrow(SyntaxNode node, SemanticModel model)
    {
        if (node is ThrowStatementSyntax or ThrowExpressionSyntax && !IsArgumentExceptionThrow(node, model))
            return true;

        IOperation? Operation = model.GetOperation(node);

        if (Operation is IInvocationOperation Invocation)
            SupportRules.CheckTypeParameterReceiver(Invocation);

        return node switch
        {
            InvocationExpressionSyntax => CallCanThrow(node, model),
            IdentifierNameSyntax or MemberAccessExpressionSyntax => Operation is IPropertyReferenceOperation Property && !LoopInvariantRules.IsPositionProperty(Property.Property) && PropertyAccessCanThrow(Property),
            _ => false,
        };
    }

    private bool CallCanThrow(SyntaxNode node, SemanticModel model)
        => model.GetSymbolInfo(node).Symbol is IMethodSymbol Called && !IsCallWithoutThrow(Called) && CanThrow(Called);

    // Whether a call of a method has its own translation, which cannot throw.
    private static bool IsCallWithoutThrow(IMethodSymbol method)
        => MemberRules.IsFunctionInvoke(method) || LinqRules.IsLinqMethod(method) || MemberRules.IsDebugAssert(method) || LoopInvariantRules.IsInvariantMethod(method) || TaskRules.IsTaskMember(method) ||
           GuardRules.IsArgumentGuard(method) || MemberRules.IsHasFlag(method) || MemberRules.IsEnumIsDefined(method) || MemberRules.IsNullableMember(method);

    private bool Remember(IMethodSymbol method, bool canThrow)
    {
        ThrowTable[method] = canThrow;
        return canThrow;
    }

    // The <nothrow> tag of a method is in its documentation comment, and that of an accessor in the comment of its property.
    private static bool HasNoThrowTag(IMethodSymbol method)
    {
        ISymbol Documented = method.AssociatedSymbol ?? method;

        foreach (SyntaxNode Declaration in Documented.DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            SyntaxNode Commented = Declaration is VariableDeclaratorSyntax ? Declaration.Parent?.Parent ?? Declaration : Declaration;

            if (Commented.GetLeadingTrivia().Select(p => p.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().Any(HasNoThrowElement))
                return true;
        }

        return false;
    }

    private static bool IsArgumentExceptionThrow(SyntaxNode node, SemanticModel model)
    {
        ExpressionSyntax? Thrown = node is ThrowStatementSyntax Statement ? Statement.Expression : ((ThrowExpressionSyntax)node).Expression;

        for (ITypeSymbol? Type = Thrown is null ? null : model.GetTypeInfo(Thrown).Type; Type is not null; Type = Type.BaseType)
            if (Type is INamedTypeSymbol Named && AttributeRules.GetFullName(Named) == TypeRules.ArgumentExceptionName)
                return true;

        return false;
    }

    private static bool HasNoThrowElement(DocumentationCommentTriviaSyntax comment)
        => comment.Content.OfType<XmlElementSyntax>().Any(p => p.StartTag.Name.LocalName.ValueText == "nothrow") ||
           comment.Content.OfType<XmlEmptyElementSyntax>().Any(p => p.Name.LocalName.ValueText == "nothrow");
}
