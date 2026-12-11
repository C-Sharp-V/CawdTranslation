namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

/// <content>
/// Translates the conversions of lambdas and method groups to closure types into closures, and the local variables that they capture and that are assigned into
/// cells (see the Delegate Types and Closures sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string ReceiverName = "Receiver";
    private const string CellName = "Cell";
    private const string CellValueName = "Value";
    private const string ResultName = "result";

    private readonly Dictionary<ILocalSymbol, bool> BoxedTable = new(SymbolEqualityComparer.Default);
    private readonly List<DafnyWriter> ClosureList = [];

    /// <summary>
    /// Gets whether a type is a closure type: a delegate type other than a <c>Func</c> type, whose values are closures.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a closure type; otherwise, <see langword="false"/>.</returns>
    public static bool IsClosureType(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Delegate } && !IsFuncType(type);

    // A closure type must be declared in the framework, as the action types, Predicate<T> and Comparison<T>, or in a compilation of the list.
    private void CheckClosureType(INamedTypeSymbol type, Location location)
    {
        if (!framework.TryGetType(type.OriginalDefinition, out _) && type.DeclaringSyntaxReferences.IsEmpty && !TryResolveInCompilations(type, out _))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The delegate type {type.ToDisplayString()} is not supported: only Func types, and the delegate types declared in the framework or in the compilation are.", location);
    }

    // Writes the classes of the closures of the type just translated after its declarations, and forgets them.
    private void WriteClosures(DafnyWriter writer)
    {
        foreach (DafnyWriter Closure in ClosureList)
        {
            writer.WriteLine();
            writer.Append(Closure);
        }

        ClosureList.Clear();
    }

    // The conversion of a lambda or a method group to a closure type: the creation of an instance of the class of its closure, hoisted.
    private void WriteClosureCreation(DafnyWriter writer, IDelegateCreationOperation creation)
    {
        BodyContext Context = GetCurrentBody(creation);
        INamedTypeSymbol ActionType = (INamedTypeSymbol)(creation.Type ?? throw new System.InvalidOperationException($"The conversion {creation.Syntax} has no type."));
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Location CreationLocation = creation.Syntax.GetLocation();
        CheckClosureType(ActionType, CreationLocation);

        IMethodSymbol Enclosing = GetEnclosingMethod(creation);
        List<ITypeParameterSymbol> TypeParameterList = GetClosureTypeParameters(Enclosing);
        string Name = GetClosureName(creation, Enclosing, CreationLocation);
        DafnyWriter Arguments = new();

        switch (creation.Target)
        {
            case IAnonymousFunctionOperation { Syntax: LambdaExpressionSyntax LambdaSyntax } Lambda:
                WriteLambdaClosure(creation, Lambda, LambdaSyntax, ActionType, Name, TypeParameterList, Arguments);
                break;
            case IMethodReferenceOperation Group:
                WriteMethodGroupClosure(creation, Group, ActionType, Name, TypeParameterList, Arguments);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The conversion of {creation.Target.Syntax} to {ActionType.ToDisplayString()} is not supported: only lambdas and method groups are converted to delegates.", CreationLocation);
        }

        DafnyWriter New = new();

        New.WriteText($"new {Name}", CreationCounterpart);

        if (TypeParameterList.Count > 0)
            New.WriteText($"<{string.Join(", ", TypeParameterList.Select(p => GetTypeParameterName(p, CreationLocation)))}>", CreationCounterpart);

        New.Write("(", CreationCounterpart);
        New.Append(Arguments);
        New.Write(")", CreationCounterpart);
        writer.Append(WriteValueTemporary(Context, New, ActionType, CreationCounterpart, CreationLocation));
    }

    // The method, local function or lambda whose body contains an operation.
    private static IMethodSymbol GetEnclosingMethod(IOperation operation)
        => operation.SemanticModel?.GetEnclosingSymbol(operation.Syntax.SpanStart) as IMethodSymbol
           ?? throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion {operation.Syntax} is not in the body of a method.", operation.Syntax.GetLocation());

    // The type parameters of the type that contains the conversion, then those of the member, of the local functions and of the lambdas that contain it.
    private static List<ITypeParameterSymbol> GetClosureTypeParameters(IMethodSymbol enclosing)
    {
        List<ITypeParameterSymbol> TypeParameterList = [];

        for (INamedTypeSymbol? Type = enclosing.ContainingType; Type is not null; Type = Type.ContainingType)
            TypeParameterList.InsertRange(0, Type.TypeParameters);

        TypeParameterList.AddRange(GetLocalFunctionTypeParameters(enclosing));
        return TypeParameterList;
    }

    // The hash of the member followed by /=> and the position of the conversion among the closures of the member, with the r_ prefix.
    private string GetClosureName(IDelegateCreationOperation creation, IMethodSymbol enclosing, Location location)
    {
        ISymbol Member = ToExtensionImplementation(enclosing.MethodKind is MethodKind.LocalFunction or MethodKind.AnonymousFunction ? GetContainingMember(enclosing) : enclosing);
        SemanticModel Model = creation.SemanticModel ?? GetSemanticModel(creation.Syntax.SyntaxTree);
        List<SyntaxNode> ConversionList = [.. Member.DeclaringSyntaxReferences.SelectMany(p => p.GetSyntax().DescendantNodes()).Where(p => IsClosureConversionTarget(Model.GetOperation(p)))];
        int Position = ConversionList.IndexOf(creation.Target.Syntax) + 1;

        return GetName(IdentifierKind.Closure, $"{Identifiers.GetMemberId(Member)}/=>{Position.ToString(CultureInfo.InvariantCulture)}", "closure", location);
    }

    // A lambda or a method group converted to a closure type.
    private static bool IsClosureConversionTarget(IOperation? operation)
        => operation is IAnonymousFunctionOperation or IMethodReferenceOperation && operation.Parent is IDelegateCreationOperation Conversion && IsClosureType(Conversion.Type);

    // class <<#closure>><<typeParameters>> extends <<#Action>><<typeArguments>>, with the fields, the constructor and the Invoke method of a lambda.
    private void WriteLambdaClosure(IDelegateCreationOperation creation, IAnonymousFunctionOperation lambda, LambdaExpressionSyntax syntax, INamedTypeSymbol actionType, string name, List<ITypeParameterSymbol> typeParameterList, DafnyWriter arguments)
    {
        Counterpart ArrowCounterpart = Counterpart.Of(syntax.ArrowToken);

        CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], lambda.Symbol);
        CheckAttributes(lambda.Symbol, AttributeTarget.Other);

        foreach (IParameterSymbol Parameter in lambda.Symbol.Parameters)
            CheckLambdaParameter(Parameter);

        // A local function is a method of the containing type, which the class of the closure cannot call without its captured variables.
        if (lambda.Descendants().OfType<IInvocationOperation>().FirstOrDefault(p => p.TargetMethod.MethodKind == MethodKind.LocalFunction) is IInvocationOperation LocalCall)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The lambda {syntax} is converted to {actionType.ToDisplayString()}, and calls the local function {LocalCall.TargetMethod.Name}.", LocalCall.Syntax.GetLocation());

        if (BodyCanThrow(lambda.Symbol))
            throw UnsupportedException.Create(UnsupportedCode.ThrowingClosure, $"The lambda {syntax} is converted to {actionType.ToDisplayString()}, and its body can throw.", syntax.GetLocation());

        List<ISymbol> CapturedList = GetCapturedVariables(lambda);
        INamedTypeSymbol? ReceiverType = UsesThis(lambda) ? lambda.Symbol.ContainingType : null;
        DafnyWriter Class = new();

        WriteClosureHeader(Class, name, typeParameterList, actionType, ArrowCounterpart);
        WriteClosureFields(Class, CapturedList, ReceiverType, ArrowCounterpart);
        WriteClosureInvokeHeader(Class, actionType, ArrowCounterpart);
        WriteLambdaInvokeBody(Class, lambda, syntax, actionType, ReceiverType is not null, ArrowCounterpart);
        Class.Unindent();
        Class.Write("}", ArrowCounterpart);
        Class.WriteLine();
        ClosureList.Add(Class);

        WriteCapturedValues(arguments, creation, CapturedList, ReceiverType is not null ? WriteThisValue : null);
    }

    // The variables declared outside the lambda that it uses, in the order of their declaration.
    private static List<ISymbol> GetCapturedVariables(IAnonymousFunctionOperation lambda)
    {
        TextSpan LambdaSpan = lambda.Syntax.Span;
        IEnumerable<ISymbol> Used = lambda.Descendants().Select(p => p switch
        {
            ILocalReferenceOperation Local => (ISymbol)Local.Local,
            IParameterReferenceOperation Parameter => Parameter.Parameter,
            _ => null,
        }).OfType<ISymbol>();

        return [
            .. Used.Distinct(SymbolEqualityComparer.Default)
                   .Where(p => !p.DeclaringSyntaxReferences.Any(q => q.SyntaxTree == lambda.Syntax.SyntaxTree && LambdaSpan.Contains(q.Span)))
                   .OrderBy(p => p.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? 0),
        ];
    }

    private static bool UsesThis(IAnonymousFunctionOperation lambda)
        => !lambda.Symbol.IsStatic && lambda.Descendants().Any(p => p is IInstanceReferenceOperation);

    // class <<#closure>><<typeParameters>> extends <<#Action>><<typeArguments>> {, with the bounds of the type parameters.
    private void WriteClosureHeader(DafnyWriter writer, string name, List<ITypeParameterSymbol> typeParameterList, INamedTypeSymbol actionType, Counterpart counterpart)
    {
        writer.WriteText($"class {name}", counterpart);

        if (typeParameterList.Count > 0)
        {
            writer.Write("<", counterpart);

            for (int i = 0; i < typeParameterList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", counterpart);

                WriteTypeParameter(writer, typeParameterList[i], counterpart);
            }

            writer.Write(">", counterpart);
        }

        writer.WriteText(" extends ", counterpart);
        WriteTraitType(writer, actionType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, Location.None);
        writer.WriteLine();
        writer.Write("{", counterpart);
        writer.WriteLine();
        writer.Indent();
    }

    // const <<#captured>>: <<type>> for each captured variable, const Receiver: <<type>>, and the constructor that assigns them.
    private void WriteClosureFields(DafnyWriter writer, List<ISymbol> capturedList, ITypeSymbol? receiverType, Counterpart counterpart)
    {
        List<(string Name, System.Action<DafnyWriter> WriteType)> FieldList = [.. capturedList.Select(p => (GetCapturedName(p), (System.Action<DafnyWriter>)(q => WriteCapturedType(q, p, counterpart))))];

        if (receiverType is not null)
            FieldList.Add((ReceiverName, p => WriteType(p, receiverType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, Location.None)));

        foreach ((string Name, System.Action<DafnyWriter> WriteFieldType) in FieldList)
        {
            writer.WriteText($"const {Name}: ", counterpart);
            WriteFieldType(writer);
            writer.WriteLine();
        }

        if (FieldList.Count > 0)
            writer.WriteLine();

        writer.WriteText("constructor(", counterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            writer.WriteText($"{FieldList[i].Name}: ", counterpart);
            FieldList[i].WriteType(writer);
        }

        writer.Write(")", counterpart);
        writer.WriteLine();
        writer.Write("{", counterpart);
        writer.WriteLine();
        writer.Indent();

        foreach ((string Name, _) in FieldList)
        {
            writer.WriteText($"this.{Name} := {Name};", counterpart);
            writer.WriteLine();
        }

        writer.Unindent();
        writer.Write("}", counterpart);
        writer.WriteLine();
        writer.WriteLine();
    }

    private string GetCapturedName(ISymbol variable)
        => variable is ILocalSymbol Local ? GetLocalName(Local) : GetParameterName((IParameterSymbol)variable);

    // The type of a captured variable, or Cell<<<type>>> for a boxed local variable.
    private void WriteCapturedType(DafnyWriter writer, ISymbol variable, Counterpart counterpart)
    {
        if (variable is ILocalSymbol Local && IsBoxed(Local))
        {
            WriteCellType(writer, Local.Type, counterpart);
            return;
        }

        WriteType(writer, variable is ILocalSymbol Copied ? Copied.Type : ((IParameterSymbol)variable).Type, counterpart, GetLocation(variable));
    }

    private void WriteCellType(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart)
    {
        writer.WriteText($"{CellName}<", counterpart);
        WriteType(writer, type, counterpart, Location.None);
        writer.Write(">", counterpart);
    }

    // method <<#Invoke>>(<<#arg1>>: <<type1>>, ..., <<#argM>>: <<typeM>>), with the frame clause of all methods.
    private void WriteClosureInvokeHeader(DafnyWriter writer, INamedTypeSymbol actionType, Counterpart counterpart)
    {
        IMethodSymbol Invoke = GetActionInvoke(actionType);

        writer.WriteText($"method {GetFrameworkMemberName(Invoke)}(", counterpart);

        for (int i = 0; i < Invoke.Parameters.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            writer.WriteText($"{GetParameterName(Invoke.OriginalDefinition.Parameters[i])}: ", counterpart);
            WriteType(writer, Invoke.Parameters[i].Type, counterpart, Location.None);
        }

        writer.Write(")", counterpart);

        // The result of a delegate that returns a value, as declared in the trait of its type.
        if (!Invoke.ReturnsVoid)
        {
            writer.WriteText($" returns ({ResultName}: ", counterpart);
            WriteType(writer, Invoke.ReturnType, counterpart, Location.None);
            writer.Write(")", counterpart);
        }

        writer.WriteLine();
        WriteFrame(writer, counterpart);
    }

    private static IMethodSymbol GetActionInvoke(INamedTypeSymbol actionType)
        => actionType.DelegateInvokeMethod ?? throw new System.InvalidOperationException($"The delegate type {actionType.ToDisplayString()} has no Invoke method.");

    // The body of the lambda, after the declaration of each of its parameters with the value of the parameter of Invoke at the same position.
    private void WriteLambdaInvokeBody(DafnyWriter writer, IAnonymousFunctionOperation lambda, LambdaExpressionSyntax syntax, INamedTypeSymbol actionType, bool hasReceiver, Counterpart counterpart)
    {
        IMethodSymbol Invoke = GetActionInvoke(actionType);

        writer.Write("{", counterpart);
        writer.WriteLine();
        writer.Indent();

        for (int i = 0; i < lambda.Symbol.Parameters.Length; i++)
        {
            IParameterSymbol Parameter = lambda.Symbol.Parameters[i];

            writer.WriteText($"var {GetParameterName(Parameter)}: ", counterpart);
            WriteType(writer, Parameter.Type, counterpart, GetLocation(Parameter));
            writer.WriteText($" := {GetParameterName(Invoke.OriginalDefinition.Parameters[i])};", counterpart);
            writer.WriteLine();
        }

        BodyContext Context = new(writer, lambda.Symbol, isThrowing: false, []);
        BodyContext? PreviousBody = CurrentBody;
        string? PreviousThis = ThisReplacement;

        CurrentBody = Context;
        ThisReplacement = hasReceiver ? ReceiverName : null;

        try
        {
            if (syntax.Block is BlockSyntax Block)
                WriteStatements(Context, Block.Statements);
            else
                WriteLambdaExpressionBody(Context, lambda, counterpart);
        }
        finally
        {
            CurrentBody = PreviousBody;
            ThisReplacement = PreviousThis;
        }

        if (Context.LocalFunctionList.Count > 0)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The lambda {syntax} is converted to {actionType.ToDisplayString()}, and declares a local function.", syntax.GetLocation());

        writer.Unindent();
        writer.Write("}", counterpart);
        writer.WriteLine();
    }

    // An expression body is an expression statement, or the value of the result for a delegate that returns a value.
    private void WriteLambdaExpressionBody(BodyContext context, IAnonymousFunctionOperation lambda, Counterpart counterpart)
    {
        foreach (IOperation Operation in lambda.Body.Operations)
        {
            if (Operation is IExpressionStatementOperation Statement)
                RecoverStatement(context, () => WriteExpressionStatement(context, Statement.Operation, counterpart));
            else if (Operation is IReturnOperation { ReturnedValue: IOperation Value })
                RecoverStatement(context, () => WriteResultAssignment(context, Value, counterpart));
            else if (Operation is not IReturnOperation { ReturnedValue: null })
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedStatement, $"The body of the lambda {lambda.Syntax} is not supported.", lambda.Syntax.GetLocation());
        }
    }

    // result := <<value>>;
    private void WriteResultAssignment(BodyContext context, IOperation value, Counterpart counterpart)
    {
        DafnyWriter Value = TranslateValue(context, value);

        context.Writer.WriteText($"{ResultName} := ", counterpart);
        context.Writer.Append(Value);
        context.Writer.Write(";", counterpart);
        context.Writer.WriteLine();
    }

    // The values of the captured variables, in the order of the fields: the variable itself, or its cell for a boxed variable, and this.
    private void WriteCapturedValues(DafnyWriter writer, IOperation creation, List<ISymbol> capturedList, System.Action<DafnyWriter, Counterpart>? writeReceiver)
    {
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        bool IsFirst = true;

        foreach (ISymbol Variable in capturedList)
        {
            if (!IsFirst)
                writer.WriteText(", ", CreationCounterpart);

            IsFirst = false;
            writer.Write(GetCapturedName(Variable), CreationCounterpart);
        }

        if (writeReceiver is null)
            return;

        if (!IsFirst)
            writer.WriteText(", ", CreationCounterpart);

        writeReceiver(writer, CreationCounterpart);
    }

    // this, or the receiver of the closure whose body is being written.
    private void WriteThisValue(DafnyWriter writer, Counterpart counterpart)
        => writer.Write(ThisReplacement ?? "this", counterpart);

    // class <<#closure>><<typeParameters>> extends <<#Action>><<typeArguments>>, whose Invoke method calls the method of a method group.
    private void WriteMethodGroupClosure(IDelegateCreationOperation creation, IMethodReferenceOperation group, INamedTypeSymbol actionType, string name, List<ITypeParameterSymbol> typeParameterList, DafnyWriter arguments)
    {
        Location GroupLocation = group.Syntax.GetLocation();
        Counterpart GroupCounterpart = Counterpart.Of(group.Syntax);
        IMethodSymbol Method = CheckGroupMethod(group, actionType, GroupLocation);
        IMethodSymbol Invoke = GetActionInvoke(actionType);
        ITypeSymbol? ReceiverType = Method.IsStatic ? null : group.Instance?.Type ?? Method.ContainingType;
        DafnyWriter Class = new();

        WriteClosureHeader(Class, name, typeParameterList, actionType, GroupCounterpart);
        WriteClosureFields(Class, [], ReceiverType, GroupCounterpart);
        WriteClosureInvokeHeader(Class, actionType, GroupCounterpart);
        Class.Write("{", GroupCounterpart);
        Class.WriteLine();
        Class.Indent();

        if (!Invoke.ReturnsVoid)
            Class.WriteText($"{ResultName} := ", GroupCounterpart);

        if (ReceiverType is null)
            WriteStaticPrefix(Class, Method.ContainingType, GroupCounterpart, GroupLocation);
        else
            Class.WriteText($"{ReceiverName}.", GroupCounterpart);

        Class.WriteText($"{GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(Method.OriginalDefinition)), Method.Name, GroupLocation)}({string.Join(", ", Invoke.OriginalDefinition.Parameters.Select(GetParameterName))});", GroupCounterpart);
        Class.WriteLine();
        Class.Unindent();
        Class.Write("}", GroupCounterpart);
        Class.WriteLine();
        Class.Unindent();
        Class.Write("}", GroupCounterpart);
        Class.WriteLine();
        ClosureList.Add(Class);

        if (ReceiverType is not null)
            WriteCapturedValues(arguments, creation, [], (p, c) => WriteGroupReceiver(p, group, c));
    }

    // The receiver of a method group, evaluated at the conversion, or this if it is not written.
    private void WriteGroupReceiver(DafnyWriter writer, IMethodReferenceOperation group, Counterpart counterpart)
    {
        if (group.Instance is IOperation Instance)
            WriteValue(writer, Instance);
        else
            WriteThisValue(writer, counterpart);
    }

    // The method of a method group returns the type that the delegate returns, or void, has no out or ref parameter and no type parameter, is not a local
    // function, an extension member or a method of a structure, and cannot throw.
    private IMethodSymbol CheckGroupMethod(IMethodReferenceOperation group, INamedTypeSymbol actionType, Location location)
    {
        IMethodSymbol Method = group.Method;
        IMethodSymbol Invoke = GetActionInvoke(actionType);
        bool HasSameResult = Invoke.ReturnsVoid ? Method.ReturnsVoid : !Method.ReturnsVoid && SymbolEqualityComparer.Default.Equals(Method.ReturnType, Invoke.ReturnType);

        if (!HasSameResult || Method.Parameters.Any(IsReferenceParameter) || !Method.TypeParameters.IsEmpty || Method.MethodKind == MethodKind.LocalFunction || Method.IsExtensionMethod || Method.ContainingType.IsExtension || Method.ContainingType.TypeKind == TypeKind.Struct)
            throw UnsupportedException.Create(UnsupportedCode.MethodGroupConversion, $"The method {Method.ToDisplayString()} is converted to {actionType.ToDisplayString()}, and returns another type than the delegate, has out or ref parameters or type parameters, or is a local function, an extension member or a method of a structure.", location);

        IMethodSymbol Resolved = ResolveMember(Method, location);

        return CanThrow(Resolved)
            ? throw UnsupportedException.Create(UnsupportedCode.ThrowingClosure, $"The method {Method.ToDisplayString()} is converted to {actionType.ToDisplayString()}, and can throw.", location)
            : Resolved;
    }

    /// <summary>
    /// Gets whether a local variable is boxed: a lambda converted to a closure type captures it, and it is assigned after its declaration.
    /// </summary>
    /// <param name="local">The local variable.</param>
    /// <returns><see langword="true"/> if the variable is boxed; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The variable must be boxed, and cannot be.</exception>
    private bool IsBoxed(ILocalSymbol local)
    {
        if (BoxedTable.TryGetValue(local, out bool IsCached))
            return IsCached;

        bool Result = false;

        if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Declaration &&
            Declaration.Ancestors().FirstOrDefault(p => p is MemberDeclarationSyntax or AccessorDeclarationSyntax) is SyntaxNode Member)
        {
            SemanticModel Model = GetSemanticModel(Declaration.SyntaxTree);
            List<IOperation> ReferenceList = [.. Member.DescendantNodes().Select(p => Model.GetOperation(p)).OfType<ILocalReferenceOperation>().Where(p => p.Local.Equals(local, SymbolEqualityComparer.Default))];

            Result = ReferenceList.Any(IsWrittenReference) && ReferenceList.Any(p => IsCapturedByClosure(p, Declaration));

            if (Result)
                CheckBoxedDeclaration(local, Declaration);
        }

        BoxedTable[local] = Result;
        return Result;
    }

    // A reference inside a lambda converted to a closure type, which doesn't contain the declaration of the variable.
    private static bool IsCapturedByClosure(IOperation reference, SyntaxNode declaration)
    {
        for (IOperation? Current = reference.Parent; Current is not null; Current = Current.Parent)
            if (Current is IAnonymousFunctionOperation Lambda && Lambda.Parent is IDelegateCreationOperation Creation && IsClosureType(Creation.Type) && !Lambda.Syntax.Span.Contains(declaration.Span))
                return true;

        return false;
    }

    // A boxed variable is declared by a local declaration statement, with an initializer.
    private static void CheckBoxedDeclaration(ILocalSymbol local, SyntaxNode declaration)
    {
        if (declaration is not VariableDeclaratorSyntax { Initializer: not null, Parent.Parent: LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The variable {local.Name} is captured by a closure and assigned, and is not declared by a local declaration with an initializer.", declaration.GetLocation());
    }

    // var <<#name>>: Cell<<<type>>> := new Cell<<<type>>>(<<value>>);
    private void WriteBoxedDeclarator(BodyContext context, VariableDeclarationSyntax declaration, VariableDeclaratorSyntax declarator, ILocalSymbol local)
    {
        DafnyWriter Writer = context.Writer;
        Counterpart TypeCounterpart = Counterpart.Of(declaration.Type);
        EqualsValueClauseSyntax Initializer = declarator.Initializer ?? throw new System.InvalidOperationException($"The boxed variable {local.Name} has no initializer.");
        DafnyWriter Value = TranslateValue(context, GetOperation<IVariableInitializerOperation>(Initializer).Value);

        Writer.Write("var", TypeCounterpart);
        Writer.WriteSpace();
        Writer.Write(GetLocalName(local), Counterpart.Of(declarator.Identifier));
        Writer.WriteText(": ", TypeCounterpart);
        WriteCellType(Writer, local.Type, TypeCounterpart);
        Writer.WriteText(" := new ", Counterpart.Of(Initializer.EqualsToken));
        WriteCellType(Writer, local.Type, TypeCounterpart);
        Writer.Write("(", TypeCounterpart);
        Writer.Append(Value);
        Writer.Write(")", TypeCounterpart);
        Writer.Write(";", TypeCounterpart);
        Writer.WriteLine();
    }

    // == or != between two action values, neither of which is null: C# compares their targets and methods, not their references.
    private static bool IsActionComparison(IBinaryOperation binary)
        => (IsClosureType(StripReferenceConversion(binary.LeftOperand).Type) || IsClosureType(StripReferenceConversion(binary.RightOperand).Type)) &&
           !IsNullConstant(binary.LeftOperand) && !IsNullConstant(binary.RightOperand);

    private static bool IsNullConstant(IOperation operand)
        => operand.ConstantValue is { HasValue: true, Value: null };

    // <<#name>>.Value, the variable of a boxed local.
    private void WriteBoxedVariable(DafnyWriter writer, ILocalReferenceOperation local)
    {
        Counterpart LocalCounterpart = Counterpart.Of(local.Syntax);

        writer.Write(GetLocalName(local.Local), LocalCounterpart);
        writer.WriteText($".{CellValueName}", LocalCounterpart);
    }
}
