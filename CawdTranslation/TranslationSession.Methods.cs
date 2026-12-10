namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates methods, their parameters and their frame (see the Method, Parameters and Throwing Methods sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string FrameClause = "modifies (iset o: object {:nowarn} | true)";
    private const string ArgumentExceptionName = "System.ArgumentException";

    private readonly Dictionary<IMethodSymbol, bool> ThrowTable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IMethodSymbol> ThrowInProgressSet = new(SymbolEqualityComparer.Default);
    private bool IsThrowAnalysisTentative;

    /// <summary>
    /// Gets whether a method of the compilation can throw (see the Throwing Methods section): the decision is made by its root method, which cannot throw if it has a <c>&lt;nothrow&gt;</c> tag, and can throw if it is abstract, declared in an interface or virtual; otherwise, by its body.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method can throw; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The method has several root methods.</exception>
    public bool CanThrow(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (ThrowTable.TryGetValue(Method, out bool Cached))
            return Cached;

        // The Invoke method of a delegate type cannot throw, since a closure cannot (see the Closures section).
        if (Method.MethodKind == MethodKind.DelegateInvoke && IsClosureType(Method.ContainingType))
            return Remember(Method, false);

        // ToFrozenDictionary throws for two equal keys, which a precondition cannot exclude, since the comparer is not known to Dafny.
        if (IsFrozenCreation(Method))
            return Remember(Method, Method.Name == ToFrozenDictionaryName);

        // A method of another compilation of the list is decided by its source, and a method declared in the framework by its contract.
        if (!IsOwnSource(Method))
        {
            IMethodSymbol Resolved = ResolveMember(Method, Location.None).OriginalDefinition;

            return Remember(Method, Resolved.DeclaringSyntaxReferences.IsEmpty ? FrameworkMethodCanThrow(Resolved) : CanThrow(Resolved));
        }

        IMethodSymbol Root = GetRootMethod(Method);

        // A root method without source that is declared, in the framework, in an external type or in another compilation of the list, decides with its own rule, so
        // that the methods that override or implement it have its Dafny signature. A root method that the framework excludes doesn't constrain them.
        if (Root.DeclaringSyntaxReferences.IsEmpty && (framework.IsDeclaredMethod(Root) || IsDeclaredExternalMethod(Root) || TryResolveInCompilations(Root.ContainingType, out _)))
            return Remember(Method, CanThrow(Root));

        // A generated method can throw, unless it overrides or implements a method whose rule gives it its Dafny signature.
        if (IsGeneratedMember(Method))
            return Remember(Method, SymbolEqualityComparer.Default.Equals(Root, Method) || CanThrow(Root));

        // An unverified method can throw unless it has the <nothrow> tag, with the same exception for a method that overrides or implements another.
        if (IsUnverifiedMember(Method))
            return Remember(Method, SymbolEqualityComparer.Default.Equals(Root, Method) ? !HasNoThrowTag(Method) : CanThrow(Root));

        // A pure method is a function, which cannot throw.
        if (HasNoThrowTag(Root) || IsPureMethod(Method))
            return Remember(Method, false);

        if (Root.IsAbstract || Root.ContainingType.TypeKind == TypeKind.Interface || Root.IsVirtual)
            return Remember(Method, true);

        // A set of methods that call each other, and that have no other reason to throw, cannot throw: a method being analyzed is assumed not to throw,
        // and a result that relies on this assumption is not remembered, except for the method whose analysis started it.
        if (!ThrowInProgressSet.Add(Method))
        {
            IsThrowAnalysisTentative = true;
            return false;
        }

        bool IsOutermost = ThrowInProgressSet.Count == 1;
        bool Result;

        // The analysis can be abandoned by an unsupported feature, and the translation then resumes.
        try
        {
            Result = BodyCanThrow(Method);
        }
        catch (UnsupportedException)
        {
            if (IsOutermost)
                IsThrowAnalysisTentative = false;

            throw;
        }
        finally
        {
            _ = ThrowInProgressSet.Remove(Method);
        }

        if (IsOutermost || !IsThrowAnalysisTentative)
            ThrowTable[Method] = Result;

        if (IsOutermost)
            IsThrowAnalysisTentative = false;

        return Result;
    }

    private bool Remember(IMethodSymbol method, bool canThrow)
    {
        ThrowTable[method] = canThrow;
        return canThrow;
    }

    private IMethodSymbol GetRootMethod(IMethodSymbol method)
        => Identifiers.TryGetRootMethod(method, framework, out IMethodSymbol Root, out Unsupported Feature) ? Root : throw new UnsupportedException(Feature);

    // A throw of an exception other than an argument exception, or a call of a method that can throw, makes the body throw.
    private bool BodyCanThrow(IMethodSymbol method)
    {
        foreach (SyntaxNode Declaration in method.DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            SemanticModel Model = GetSemanticModel(Declaration.SyntaxTree);

            // The bodies of local functions and lambdas are analyzed when they are called.
            foreach (SyntaxNode Node in Declaration.DescendantNodes(p => p == Declaration || p is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax) || IsLinqLambda(p, Model)))
            {
                if (Node is ThrowStatementSyntax or ThrowExpressionSyntax && !IsArgumentExceptionThrow(Node, Model))
                    return true;

                if (Model.GetOperation(Node) is IInvocationOperation Invocation)
                    CheckTypeParameterReceiver(Invocation);

                if (Node is InvocationExpressionSyntax && Model.GetSymbolInfo(Node).Symbol is IMethodSymbol Called && !IsFunctionInvoke(Called) && !IsLinqMethod(Called) && !IsDebugAssert(Called) && !IsTaskMember(Called) && !IsArgumentGuard(Called) && !IsHasFlag(Called) && !IsEnumIsDefined(Called) && !IsNullableMember(Called) && CanThrow(Called))
                    return true;

                if (Node is IdentifierNameSyntax or MemberAccessExpressionSyntax && Model.GetOperation(Node) is IPropertyReferenceOperation Property && PropertyAccessCanThrow(Property))
                    return true;
            }
        }

        return false;
    }

    // A property access calls its set accessor if it is assigned, its get accessor if it is read, and both for a compound assignment, an increment or a decrement.
    // A pure getter, a framework function and the members of arrays and nullable value types cannot throw.
    private bool PropertyAccessCanThrow(IPropertyReferenceOperation property)
    {
        IPropertySymbol Property = property.Property;

        if (IsArrayMember(Property) || IsNullableMember(Property) || IsTaskMember(Property))
            return false;

        bool IsAssigned = property.Parent is IAssignmentOperation Assignment && Assignment.Target == property;
        bool IsRead = !IsAssigned || property.Parent is ICompoundAssignmentOperation;
        bool IsWritten = IsAssigned || property.Parent is IIncrementOrDecrementOperation;

        return (IsRead && Property.GetMethod is IMethodSymbol Getter && !IsFrameworkFunction(Getter) && !IsPureGetterRead(Getter) && CanThrow(Getter)) ||
               (IsWritten && Property.SetMethod is IMethodSymbol { IsInitOnly: false } Setter && !IsFrameworkFunction(Setter) && CanThrow(Setter));
    }

    private static bool IsArgumentExceptionThrow(SyntaxNode node, SemanticModel model)
    {
        ExpressionSyntax? Thrown = node is ThrowStatementSyntax Statement ? Statement.Expression : ((ThrowExpressionSyntax)node).Expression;

        for (ITypeSymbol? Type = Thrown is null ? null : model.GetTypeInfo(Thrown).Type; Type is not null; Type = Type.BaseType)
            if (Type is INamedTypeSymbol Named && AttributeRules.GetFullName(Named) == ArgumentExceptionName)
                return true;

        return false;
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

    private static bool HasNoThrowElement(DocumentationCommentTriviaSyntax comment)
        => comment.Content.OfType<XmlElementSyntax>().Any(p => p.StartTag.Name.LocalName.ValueText == "nothrow") ||
           comment.Content.OfType<XmlEmptyElementSyntax>().Any(p => p.Name.LocalName.ValueText == "nothrow");

    private void WriteMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        CheckMethod(method, syntax);

        IMethodSymbol? Signature = GetAnnotationSignature(method);

        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);
        Location NameLocation = syntax.Identifier.GetLocation();
        string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(method)), method.Name, NameLocation);

        if (IsPureMethod(method))
        {
            WritePureMethod(writer, method, syntax, Name, NameCounterpart);
            return;
        }

        bool IsThrowing = CanThrow(method);

        if (method.IsAbstract)
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
            return;
        }

        if (method.IsVirtual || method.IsOverride || Signature is not null)
        {
            string ImplementationName = GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(method), method.Name, NameLocation);

            if (Signature is not null)
            {
                WriteAnnotationDispatcher(writer, method, syntax, Signature, Name, ImplementationName, NameCounterpart, IsThrowing);
            }
            else
            {
                WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
                WriteDispatcherBody(writer, method, ImplementationName, NameCounterpart, IsThrowing);
            }

            writer.WriteLine();
            WriteMethodHeader(writer, method, syntax, ImplementationName, NameCounterpart, IsThrowing);
        }
        else
        {
            WriteMethodHeader(writer, method, syntax, Name, NameCounterpart, IsThrowing);
        }

        WriteBody(writer, method, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    private static void CheckMethod(IMethodSymbol method, MethodDeclarationSyntax syntax)
    {
        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.VirtualKeyword, SyntaxKind.OverrideKeyword, SyntaxKind.SealedKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.ExternKeyword, SyntaxKind.PartialKeyword], method);
        CheckAttributes(method, AttributeTarget.Other);

        foreach (AttributeData Attribute in method.GetReturnTypeAttributes())
            if (Attribute.AttributeClass is not INamedTypeSymbol Class || !AttributeRules.IsIgnored(Class, AttributeTarget.Other))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAttribute, $"The attribute {Attribute.AttributeClass?.ToDisplayString()} is not supported.", Attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? syntax.GetLocation(), Attribute.AttributeClass);

        if (syntax.ExplicitInterfaceSpecifier is not null)
            throw UnsupportedException.Create(UnsupportedCode.ExplicitInterfaceImplementation, $"The explicit interface implementation {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (method.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of {method.ToDisplayString()} is not supported.", syntax.ReturnType.GetLocation());

        if (method.IsPartialDefinition || method.PartialImplementationPart is not null || method.PartialDefinitionPart is not null)
            throw UnsupportedException.Create(UnsupportedCode.PartialMethod, $"The partial method {method.ToDisplayString()} is not supported.", syntax.Identifier.GetLocation());

        if (!method.IsAbstract && syntax.Body is null && syntax.ExpressionBody is null)
            throw UnsupportedException.Create(UnsupportedCode.MethodWithoutBody, $"The method {method.ToDisplayString()} has no body.", syntax.Identifier.GetLocation());
    }

    private static void CheckMemberModifiers(SyntaxTokenList modifiers, SyntaxKind[] supportedKinds, ISymbol member)
    {
        foreach (SyntaxToken Modifier in modifiers)
        {
            bool IsIgnored = Modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword;

            // Asynchronous code is translated as synchronous code, and async is ignored where it is supported.
            if (Modifier.IsKind(SyntaxKind.AsyncKeyword))
            {
                CheckAsyncModifier(Modifier, member);
                continue;
            }

            if (!IsIgnored && !supportedKinds.Contains(Modifier.Kind()))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedModifier, $"The modifier {Modifier.ValueText} of {member.ToDisplayString()} is not supported.", Modifier.GetLocation());
        }
    }

    // method <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>), followed by the frame clause.
    private void WriteMethodHeader(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax, string name, Counterpart nameCounterpart, bool isThrowing)
    {
        if (method.IsStatic)
        {
            writer.Write("static", nameCounterpart);
            writer.WriteSpace();
        }

        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        WriteParameters(writer, method, syntax.ParameterList);
        WriteReturns(writer, GetResultType(method), GetReferenceParameters(method), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), isThrowing);
        writer.WriteLine();
        WriteFrameWithContracts(writer, method, nameCounterpart, isThrowing);
    }

    private void WriteMethodTypeParameters(DafnyWriter writer, IMethodSymbol method, TypeParameterListSyntax? syntax, Counterpart nameCounterpart)
    {
        List<NullableForm> FormList = GetNullableForms(method, GetLocation(method));

        if (method.TypeParameters.IsEmpty && FormList.Count == 0)
            return;

        // The type parameters of a method whose root is declared in the framework have no bounds.
        bool HasBounds = !GetRootMethod(method).DeclaringSyntaxReferences.IsEmpty;

        writer.Write("<", syntax is null ? nameCounterpart : Counterpart.Of(syntax.LessThanToken));

        for (int i = 0; i < method.TypeParameters.Length; i++)
        {
            if (i > 0)
            {
                writer.Write(",", syntax is null ? nameCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            if (HasBounds)
                WriteTypeParameter(writer, method.TypeParameters[i], addedCounterpart: null);
            else
                writer.Write(GetTypeParameterName(method.TypeParameters[i], GetLocation(method.TypeParameters[i])), CounterpartOf(method.TypeParameters[i]));
        }

        WriteNullableForms(writer, FormList, nameCounterpart, isFirst: method.TypeParameters.IsEmpty);
        writer.Write(">", syntax is null ? nameCounterpart : Counterpart.Of(syntax.GreaterThanToken));
    }

    /// <summary>
    /// Writes the parameters of a method or a constructor, in parentheses. An <see langword="out"/> parameter is left out, and a <see langword="ref"/> parameter is written with the name of its incoming value (see the Reference Parameters section).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method or the constructor.</param>
    /// <param name="syntax">The parameter list in the source, or <see langword="null"/> for an implicit constructor.</param>
    /// <param name="extraParameters">The parameters added after those of the method, such as the members of an initializer constructor, if any.</param>
    /// <param name="typeSource">The method whose parameter types are written instead of those of the method, such as the method that it implements, if any.</param>
    /// <exception cref="UnsupportedException">A parameter has a modifier that is not supported.</exception>
    private void WriteParameters(DafnyWriter writer, IMethodSymbol method, ParameterListSyntax? syntax, List<(string Name, ITypeSymbol Type, Counterpart Counterpart)>? extraParameters = null, IMethodSymbol? typeSource = null)
    {
        Counterpart ListCounterpart = syntax is null ? CounterpartOf(method.ContainingType) : Counterpart.Of(syntax.OpenParenToken);
        bool IsFirst = true;

        writer.Write("(", ListCounterpart);

        for (int i = 0; i < method.Parameters.Length; i++)
        {
            IParameterSymbol Parameter = method.Parameters[i];

            CheckParameter(method, Parameter);

            if (Parameter.RefKind == RefKind.Out)
                continue;

            if (!IsFirst)
            {
                writer.Write(",", syntax is null ? ListCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            IsFirst = false;
            WriteParameter(writer, Parameter, syntax?.Parameters[i], typeSource?.Parameters[i].Type ?? Parameter.Type);
        }

        foreach ((string Name, ITypeSymbol Type, Counterpart Counterpart) in extraParameters ?? [])
        {
            if (!IsFirst)
                writer.WriteText(", ", Counterpart);

            IsFirst = false;
            writer.Write(Name, Counterpart);
            writer.WriteText(": ", Counterpart);
            WriteType(writer, Type, Counterpart, Location.None);
        }

        writer.Write(")", syntax is null ? ListCounterpart : Counterpart.Of(syntax.CloseParenToken));
    }

    // A constructor cannot have out or ref parameters, since a Dafny constructor has no return values.
    private static void CheckParameter(IMethodSymbol method, IParameterSymbol parameter)
    {
        Location ParameterLocation = GetLocation(parameter);

        // The attributes of a parameter without source, such as those that the compiler emits for nullable annotations, are not written by the developer.
        if (!parameter.DeclaringSyntaxReferences.IsEmpty)
            CheckAttributes(parameter, AttributeTarget.Parameter);

        // An out parameter is implicitly scoped. The scoped modifier of a span only restricts where the span escapes, and is ignored.
        if ((parameter.ScopedKind != ScopedKind.None && parameter.RefKind != RefKind.Out && !IsScopedSpan(parameter)) || (parameter.IsParams && !IsSupportedParamsType(parameter.Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The modifier of the parameter {parameter.Name} is not supported.", ParameterLocation);

        if (method.MethodKind == MethodKind.Constructor && IsReferenceParameter(parameter))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The {(parameter.RefKind == RefKind.Out ? "out" : "ref")} parameter {parameter.Name} of the constructor {method.ToDisplayString()} is not supported.", ParameterLocation);
    }

    private void WriteParameter(DafnyWriter writer, IParameterSymbol parameter, ParameterSyntax? syntax, ITypeSymbol type)
    {
        Counterpart NameCounterpart = syntax is null ? CounterpartOf(parameter) : Counterpart.Of(syntax.Identifier);

        writer.Write(parameter.RefKind == RefKind.Ref ? GetIncomingName(parameter) : GetParameterName(parameter), NameCounterpart);
        writer.Write(":", NameCounterpart);
        writer.WriteSpace();

        Counterpart TypeCounterpart = syntax?.Type is TypeSyntax Type ? Counterpart.Of(Type) : NameCounterpart;

        // A sequence parameter is the sequence of its argument, evaluated at the call.
        if (IsSequenceParameter(parameter) && type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] })
            WriteSequenceParameterType(writer, ElementType, TypeCounterpart, GetLocation(parameter));
        else
            WriteType(writer, type, TypeCounterpart, GetLocation(parameter));
    }

    /// <summary>
    /// Gets the name of the incoming value of a <see langword="ref"/> parameter: the hash of the parameter, with the <c>o_</c> prefix.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The name.</returns>
    public string GetIncomingName(IParameterSymbol parameter)
        => GetName(IdentifierKind.IncomingValue, Identifiers.GetLocalId(GetContainerId(parameter.ContainingSymbol), parameter.Name), parameter.Name, GetLocation(parameter));

    // The out and ref parameters of a method, which are translated to additional return values. An in or ref readonly parameter is a plain parameter.
    private static List<IParameterSymbol> GetReferenceParameters(IMethodSymbol method)
        => [.. method.Parameters.Where(IsReferenceParameter)];

    private static bool IsReferenceParameter(IParameterSymbol parameter)
        => parameter.RefKind is RefKind.Ref or RefKind.Out;

    // A method that can throw returns an Outcome, of () if the C# method returns void, or of a tuple with the values of its out and ref parameters.
    // A method that cannot throw returns the values of its out and ref parameters after its result.
    private void WriteReturns(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location, bool isThrowing)
    {
        if (returnType is null && !isThrowing && referenceParameters.Count == 0)
            return;

        writer.WriteSpace();
        writer.WriteText("returns (", counterpart);

        if (isThrowing)
            WriteOutcomeType(writer, returnType, referenceParameters, counterpart, location);
        else
            WriteReturnValues(writer, returnType, referenceParameters, counterpart, location);

        writer.Write(")", counterpart);
    }

    private void WriteOutcomeType(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location)
    {
        bool IsTuple = referenceParameters.Count > 0;

        writer.WriteText("result: Outcome<", counterpart);

        if (IsTuple)
            writer.Write("(", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            WriteType(writer, returnType, counterpart, location);

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            writer.WriteText(", ", counterpart);
            WriteType(writer, Parameter.Type, CounterpartOf(Parameter), GetLocation(Parameter));
        }

        if (IsTuple)
            writer.Write(")", counterpart);

        writer.Write(">", counterpart);
    }

    private void WriteReturnValues(DafnyWriter writer, ITypeSymbol? returnType, List<IParameterSymbol> referenceParameters, Counterpart counterpart, Location location)
    {
        bool IsFirst = true;

        if (returnType is not null)
        {
            writer.WriteText("result: ", counterpart);
            WriteType(writer, returnType, counterpart, location);
            IsFirst = false;
        }

        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            Counterpart ParameterCounterpart = CounterpartOf(Parameter);

            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            writer.Write(GetParameterName(Parameter), ParameterCounterpart);
            writer.WriteText(": ", ParameterCounterpart);
            WriteType(writer, Parameter.Type, ParameterCounterpart, GetLocation(Parameter));
        }
    }

    /// <summary>
    /// Writes the frame clause of a method or a constructor, on its own indented line.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="counterpart">The counterpart of the tokens, the name of the method.</param>
    public static void WriteFrame(DafnyWriter writer, Counterpart counterpart)
    {
        writer.Indent();
        writer.WriteText(FrameClause, counterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    // The dispatcher method only calls the implementation method, which has the same type parameters and parameters, and returns its return values.
    private void WriteDispatcherBody(DafnyWriter writer, IMethodSymbol method, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        List<string> TargetList = [];

        if (isThrowing || GetResultType(method) is not null)
            TargetList.Add("result");

        if (!isThrowing)
            TargetList.AddRange(GetReferenceParameters(method).Select(GetParameterName));

        IEnumerable<string> Arguments = method.Parameters.Where(p => p.RefKind != RefKind.Out).Select(p => p.RefKind == RefKind.Ref ? GetIncomingName(p) : GetParameterName(p));

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (TargetList.Count > 0)
            writer.WriteText($"{string.Join(", ", TargetList)} := ", nameCounterpart);

        writer.Write(implementationName, nameCounterpart);

        if (!method.TypeParameters.IsEmpty)
            writer.WriteText($"<{string.Join(", ", method.TypeParameters.Select(p => GetTypeParameterName(p, GetLocation(p))))}>", nameCounterpart);

        writer.WriteText($"({string.Join(", ", Arguments)});", nameCounterpart);
        writer.WriteLine();

        if (TargetList.Count > 0)
        {
            writer.WriteText("return;", nameCounterpart);
            writer.WriteLine();
        }

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the body of a method, of an accessor or of a constructor body method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method, the accessor or the constructor.</param>
    /// <param name="body">The block body, if any.</param>
    /// <param name="statements">The statements of the block body to translate.</param>
    /// <param name="expressionBody">The expression body, if any.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <param name="prologue">Writes statements before the body, such as the initialization of the static fields before the body of a static constructor.</param>
    /// <exception cref="UnsupportedException">A statement is not supported.</exception>
    private void WriteBody(DafnyWriter writer, IMethodSymbol method, BlockSyntax? body, IEnumerable<StatementSyntax> statements, ArrowExpressionClauseSyntax? expressionBody, Counterpart nameCounterpart, bool isThrowing, Action<BodyContext>? prologue = null)
    {
        List<IParameterSymbol> ReferenceParameters = method.MethodKind == MethodKind.Constructor ? [] : GetReferenceParameters(method);
        bool ReturnsVoid = method.MethodKind == MethodKind.Constructor ? method.ReturnsVoid : GetResultType(method) is null;
        Counterpart OpenCounterpart = body is not null ? Counterpart.Of(body.OpenBraceToken) : expressionBody is not null ? Counterpart.Of(expressionBody.ArrowToken) : nameCounterpart;
        Counterpart CloseCounterpart = body is not null ? Counterpart.Of(body.CloseBraceToken) : OpenCounterpart;

        ReportProgress();
        writer.Write("{", OpenCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteReferenceParameterPrologue(writer, ReferenceParameters, isThrowing);

        BodyContext Context = new(writer, method, isThrowing, ReferenceParameters);

        WritePrologue(Context, prologue);

        if (isThrowing && ReturnsVoid && ReferenceParameters.Count == 0)
        {
            writer.WriteText("result := Normal(());", nameCounterpart);
            writer.WriteLine();
        }

        WriteBodyStatements(Context, body is null ? null : statements, expressionBody);

        // A constructor of a structure builds the value of the structure from the local variables of its fields.
        if (Context.StructureValue is string StructureValue)
        {
            writer.WriteText($"result := {StructureValue};", CloseCounterpart);
            writer.WriteLine();
        }

        // With out and ref parameters, the normal result of a void method is assigned when the body completes, since it includes their final values.
        if (isThrowing && ReturnsVoid && ReferenceParameters.Count > 0)
        {
            writer.WriteText($"result := Normal(((), {string.Join(", ", ReferenceParameters.Select(GetParameterName))}));", CloseCounterpart);
            writer.WriteLine();
        }

        writer.Unindent();
        writer.Write("}", CloseCounterpart);
        writer.WriteLine();

        // The local functions declared in the body are methods of the same type, written after the member.
        foreach (LocalFunctionStatementSyntax LocalFunction in Context.LocalFunctionList)
            WriteLocalFunction(writer, LocalFunction);
    }

    // The prologue is written with the context as the current body, so that its hoisted parts are written before it.
    private void WritePrologue(BodyContext context, Action<BodyContext>? prologue)
    {
        BodyContext? Previous = CurrentBody;
        CurrentBody = context;

        try
        {
            prologue?.Invoke(context);
        }
        finally
        {
            CurrentBody = Previous;
        }
    }

    // In a method that cannot throw, a ref parameter is a return value initialized with its incoming value. In a method that can throw, out and ref parameters
    // are local variables.
    private void WriteReferenceParameterPrologue(DafnyWriter writer, List<IParameterSymbol> referenceParameters, bool isThrowing)
    {
        foreach (IParameterSymbol Parameter in referenceParameters)
        {
            Counterpart ParameterCounterpart = CounterpartOf(Parameter);
            bool IsRef = Parameter.RefKind == RefKind.Ref;

            if (!isThrowing && !IsRef)
                continue;

            if (isThrowing)
                writer.WriteText("var ", ParameterCounterpart);

            writer.Write(GetParameterName(Parameter), ParameterCounterpart);

            if (isThrowing)
            {
                writer.WriteText(": ", ParameterCounterpart);
                WriteType(writer, Parameter.Type, ParameterCounterpart, GetLocation(Parameter));
            }

            if (IsRef)
            {
                writer.WriteText(" := ", ParameterCounterpart);
                writer.Write(GetIncomingName(Parameter), ParameterCounterpart);
            }

            writer.Write(";", ParameterCounterpart);
            writer.WriteLine();
        }
    }
}
