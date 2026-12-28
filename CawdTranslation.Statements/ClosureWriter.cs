namespace CSharpV.Cawd.Translation.Statements;

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Translates the lambdas and the method groups converted to closure types to classes (see the Closures section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="assignments">Translates expression statements.</param>
/// <param name="statements">Translates statements.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ClosureWriter(SourceCompilations sources, DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, BoxedVariables boxed, ValueHoister hoister, CallParts parts, ErrorRecovery recovery, TranslationState state, TypeParameterWriter typeParameters, AssignmentWriter assignments, StatementWriter statements, MutableInvariantWriter mutableInvariants, IValueWriter valueWriter)
{
    private const string ReceiverName = "Receiver";
    private const string ResultName = "result";

    private readonly List<DafnyWriter> ClosureList = [];

    /// <summary>
    /// Forgets the closures of a type whose translation was abandoned.
    /// </summary>
    public void ResetClosures()
        => ClosureList.Clear();

    /// <summary>
    /// Writes the classes of the closures of the type just translated after its declarations, and forgets them.
    /// </summary>
    /// <param name="writer">The writer.</param>
    public void WriteClosures(DafnyWriter writer)
    {
        foreach (DafnyWriter Closure in ClosureList)
        {
            writer.WriteLine();
            writer.Append(Closure);
        }

        ClosureList.Clear();
    }

    /// <summary>
    /// Writes the conversion of a lambda or a method group to a closure type: the creation of an instance of the class of its closure, hoisted.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The conversion.</param>
    /// <exception cref="UnsupportedException">The lambda or the method group is not supported.</exception>
    public void WriteClosureCreation(DafnyWriter writer, IDelegateCreationOperation creation)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);
        INamedTypeSymbol ActionType = (INamedTypeSymbol)(creation.Type ?? throw new System.InvalidOperationException($"The conversion {creation.Syntax} has no type."));
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Location CreationLocation = creation.Syntax.GetLocation();
        types.CheckClosureType(ActionType, CreationLocation);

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
            New.WriteText($"<{string.Join(", ", TypeParameterList.Select(p => names.GetTypeParameterName(p, CreationLocation)))}>", CreationCounterpart);

        New.Write("(", CreationCounterpart);
        New.Append(Arguments);
        New.Write(")", CreationCounterpart);
        writer.Append(hoister.WriteValueTemporary(Context, New, ActionType, CreationCounterpart, CreationLocation));
    }

    /// <summary>
    /// Writes the header of the method that invokes a closure, with the frame clause of all methods.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="actionType">The closure type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">The type of a parameter is not supported.</exception>
    /// <remarks>
    /// method &lt;&lt;#Invoke&gt;&gt;(&lt;&lt;#arg1&gt;&gt;: &lt;&lt;type1&gt;&gt;, ..., &lt;&lt;#argM&gt;&gt;: &lt;&lt;typeM&gt;&gt;), with the frame clause of all methods.
    /// </remarks>
    public void WriteClosureInvokeHeader(DafnyWriter writer, INamedTypeSymbol actionType, Counterpart counterpart)
    {
        IMethodSymbol Invoke = GetActionInvoke(actionType);

        writer.WriteText($"method {names.GetFrameworkMemberName(Invoke)}(", counterpart);

        for (int i = 0; i < Invoke.Parameters.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            writer.WriteText($"{names.GetParameterName(Invoke.OriginalDefinition.Parameters[i])}: ", counterpart);
            types.WriteType(writer, Invoke.Parameters[i].Type, counterpart, Location.None);
        }

        writer.Write(")", counterpart);

        // The result of a delegate that returns a value, as declared in the trait of its type.
        if (!Invoke.ReturnsVoid)
        {
            writer.WriteText($" returns ({ResultName}: ", counterpart);
            types.WriteType(writer, Invoke.ReturnType, counterpart, Location.None);
            writer.Write(")", counterpart);
        }

        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
    }

    /// <summary>
    /// Gets whether an operation compares two action values, neither of which is <see langword="null"/>: C# compares their targets and methods, not their references.
    /// </summary>
    /// <param name="binary">The operation.</param>
    /// <returns><see langword="true"/> if the operation is such a comparison; otherwise, <see langword="false"/>.</returns>
    public static bool IsActionComparison(IBinaryOperation binary)
        => (TypeRules.IsClosureType(OperationRules.StripReferenceConversion(binary.LeftOperand).Type) || TypeRules.IsClosureType(OperationRules.StripReferenceConversion(binary.RightOperand).Type)) &&
           !IsNullConstant(binary.LeftOperand) && !IsNullConstant(binary.RightOperand);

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

        TypeParameterList.AddRange(DeclarationRules.GetLocalFunctionTypeParameters(enclosing));
        return TypeParameterList;
    }

    // The hash of the member followed by /=> and the position of the conversion among the closures of the member, with the r_ prefix.
    private string GetClosureName(IDelegateCreationOperation creation, IMethodSymbol enclosing, Location location)
    {
        ISymbol Member = DeclarationRules.ToExtensionImplementation(enclosing.MethodKind is MethodKind.LocalFunction or MethodKind.AnonymousFunction ? DeclarationRules.GetContainingMember(enclosing) : enclosing);
        SemanticModel Model = creation.SemanticModel ?? sources.GetSemanticModel(creation.Syntax.SyntaxTree);
        List<SyntaxNode> ConversionList = [.. Member.DeclaringSyntaxReferences.SelectMany(p => p.GetSyntax().DescendantNodes()).Where(p => IsClosureConversionTarget(Model.GetOperation(p)))];
        int Position = ConversionList.IndexOf(creation.Target.Syntax) + 1;

        return names.GetName(IdentifierKind.Closure, $"{Identifiers.GetMemberId(Member)}/=>{Position.ToString(CultureInfo.InvariantCulture)}", "closure", location);
    }

    // class <<#closure>><<typeParameters>> extends <<#Action>><<typeArguments>>, with the fields, the constructor and the Invoke method of a lambda.
    private void WriteLambdaClosure(IDelegateCreationOperation creation, IAnonymousFunctionOperation lambda, LambdaExpressionSyntax syntax, INamedTypeSymbol actionType, string name, List<ITypeParameterSymbol> typeParameterList, DafnyWriter arguments)
    {
        Counterpart ArrowCounterpart = Counterpart.Of(syntax.ArrowToken);

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], lambda.Symbol);
        SupportRules.CheckAttributes(lambda.Symbol, AttributeTarget.Other);

        foreach (IParameterSymbol Parameter in lambda.Symbol.Parameters)
            SupportRules.CheckLambdaParameter(Parameter);

        // A local function is a method of the containing type, which the class of the closure cannot call without its captured variables.
        if (lambda.Descendants().OfType<IInvocationOperation>().FirstOrDefault(p => p.TargetMethod.MethodKind == MethodKind.LocalFunction) is IInvocationOperation LocalCall)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The lambda {syntax} is converted to {actionType.ToDisplayString()}, and calls the local function {LocalCall.TargetMethod.Name}.", LocalCall.Syntax.GetLocation());

        if (analysis.BodyCanThrow(lambda.Symbol))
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
            parts.WriteStaticPrefix(Class, Method.ContainingType, GroupCounterpart, GroupLocation);
        else
            Class.WriteText($"{ReceiverName}.", GroupCounterpart);

        Class.WriteText($"{names.GetName(IdentifierKind.Method, names.GetMethodSignature(Method.OriginalDefinition), Method.Name, GroupLocation)}({string.Join(", ", Invoke.OriginalDefinition.Parameters.Select(names.GetParameterName))});", GroupCounterpart);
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

    private static bool IsNullConstant(IOperation operand)
        => operand.ConstantValue is { HasValue: true, Value: null };

    // A lambda or a method group converted to a closure type.
    private static bool IsClosureConversionTarget(IOperation? operation)
        => operation is IAnonymousFunctionOperation or IMethodReferenceOperation && operation.Parent is IDelegateCreationOperation Conversion && TypeRules.IsClosureType(Conversion.Type);

    // The variables declared outside the lambda that it uses, in the order of their declaration. A captured parameter of a primary constructor is a field of this.
    private static List<ISymbol> GetCapturedVariables(IAnonymousFunctionOperation lambda)
    {
        TextSpan LambdaSpan = lambda.Syntax.Span;
        IEnumerable<ISymbol> Used = lambda.Descendants().Select(p => p switch
        {
            ILocalReferenceOperation Local => (ISymbol)Local.Local,
            IParameterReferenceOperation Parameter when !DeclarationRules.IsCapturedParameterUse(Parameter) => Parameter.Parameter,
            _ => null,
        }).OfType<ISymbol>();

        return [
            .. Used.Distinct(SymbolEqualityComparer.Default)
                   .Where(p => !p.DeclaringSyntaxReferences.Any(q => q.SyntaxTree == lambda.Syntax.SyntaxTree && LambdaSpan.Contains(q.Span)))
                   .OrderBy(p => p.DeclaringSyntaxReferences.FirstOrDefault()?.Span.Start ?? 0),
        ];
    }

    private static bool UsesThis(IAnonymousFunctionOperation lambda)
        => !lambda.Symbol.IsStatic && lambda.Descendants().Any(p => p is IInstanceReferenceOperation || (p is IParameterReferenceOperation Parameter && DeclarationRules.IsCapturedParameterUse(Parameter)));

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

                typeParameters.WriteTypeParameter(writer, typeParameterList[i], counterpart);
            }

            writer.Write(">", counterpart);
        }

        writer.WriteText(" extends ", counterpart);
        types.WriteTraitType(writer, actionType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, Location.None);
        writer.WriteLine();
        writer.Write("{", counterpart);
        writer.WriteLine();
        writer.Indent();
    }

    // const <<#captured>>: <<type>> for each captured variable, const Receiver: <<type>>, and the constructor that assigns them.
    private void WriteClosureFields(DafnyWriter writer, List<ISymbol> capturedList, ITypeSymbol? receiverType, Counterpart counterpart)
    {
        List<(string Name, System.Action<DafnyWriter> WriteType)> FieldList = [.. capturedList.Select(p => (names.GetVariableName(p), (System.Action<DafnyWriter>)(q => WriteCapturedType(q, p, counterpart))))];

        if (receiverType is not null)
            FieldList.Add((ReceiverName, p => types.WriteType(p, receiverType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, Location.None)));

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

            writer.WriteText($"var {names.GetParameterName(Parameter)}: ", counterpart);
            types.WriteType(writer, Parameter.Type, counterpart, DeclarationRules.GetLocation(Parameter));
            writer.WriteText($" := {names.GetParameterName(Invoke.OriginalDefinition.Parameters[i])};", counterpart);
            writer.WriteLine();
        }

        BodyContext Context = new(writer, lambda.Symbol, isThrowing: false, []);
        BodyContext? PreviousBody = state.CurrentBody;
        string? PreviousThis = state.ThisReplacement;

        state.CurrentBody = Context;
        state.ThisReplacement = hasReceiver ? ReceiverName : null;

        try
        {
            mutableInvariants.StartBody(Context, hasReceiver, [syntax.Body], counterpart);

            if (syntax.Block is BlockSyntax Block)
                statements.WriteStatements(Context, Block.Statements);
            else
                WriteLambdaExpressionBody(Context, lambda, counterpart);

            Context.Checks?.WriteExitCheck();
        }
        finally
        {
            state.CurrentBody = PreviousBody;
            state.ThisReplacement = PreviousThis;
        }

        if (Context.LocalFunctionList.Count > 0)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The lambda {syntax} is converted to {actionType.ToDisplayString()}, and declares a local function.", syntax.GetLocation());

        writer.Unindent();
        writer.Write("}", counterpart);
        writer.WriteLine();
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
            writer.Write(names.GetVariableName(Variable), CreationCounterpart);
        }

        if (writeReceiver is null)
            return;

        if (!IsFirst)
            writer.WriteText(", ", CreationCounterpart);

        writeReceiver(writer, CreationCounterpart);
    }

    // The method of a method group returns the type that the delegate returns, or void, has no out or ref parameter and no type parameter, is not a local
    // function, an extension member or a method of a structure, and cannot throw.
    private IMethodSymbol CheckGroupMethod(IMethodReferenceOperation group, INamedTypeSymbol actionType, Location location)
    {
        IMethodSymbol Method = group.Method;
        IMethodSymbol Invoke = GetActionInvoke(actionType);
        bool HasSameResult = Invoke.ReturnsVoid ? Method.ReturnsVoid : !Method.ReturnsVoid && SymbolEqualityComparer.Default.Equals(Method.ReturnType, Invoke.ReturnType);

        if (!HasSameResult || Method.Parameters.Any(DeclarationRules.IsReferenceParameter) || !Method.TypeParameters.IsEmpty || Method.MethodKind == MethodKind.LocalFunction || Method.IsExtensionMethod || Method.ContainingType.IsExtension || Method.ContainingType.TypeKind == TypeKind.Struct)
            throw UnsupportedException.Create(UnsupportedCode.MethodGroupConversion, $"The method {Method.ToDisplayString()} is converted to {actionType.ToDisplayString()}, and returns another type than the delegate, has out or ref parameters or type parameters, or is a local function, an extension member or a method of a structure.", location);

        // The delegate gives a collection, and the method takes the sequence of its elements at the call.
        if (Method.Parameters.Any(p => analysis.IsSequenceParameter(p.OriginalDefinition) || MethodAnalysis.IsCopiedSequenceParameter(p)))
            throw UnsupportedException.Create(UnsupportedCode.MethodGroupConversion, $"The method {Method.ToDisplayString()} is converted to {actionType.ToDisplayString()}, and has a sequence parameter.", location);

        IMethodSymbol Resolved = members.ResolveMember(Method, location);

        return analysis.CanThrow(Resolved)
            ? throw UnsupportedException.Create(UnsupportedCode.ThrowingClosure, $"The method {Method.ToDisplayString()} is converted to {actionType.ToDisplayString()}, and can throw.", location)
            : Resolved;
    }

    // The receiver of a method group, evaluated at the conversion, or this if it is not written.
    private void WriteGroupReceiver(DafnyWriter writer, IMethodReferenceOperation group, Counterpart counterpart)
    {
        if (group.Instance is IOperation Instance)
            valueWriter.WriteValue(writer, Instance);
        else
            WriteThisValue(writer, counterpart);
    }

    // this, or the receiver of the closure whose body is being written.
    private void WriteThisValue(DafnyWriter writer, Counterpart counterpart)
        => writer.Write(state.ThisReplacement ?? "this", counterpart);

    // The type of a captured variable, or Cell<<<type>>> for a boxed local variable.
    private void WriteCapturedType(DafnyWriter writer, ISymbol variable, Counterpart counterpart)
    {
        if (variable is ILocalSymbol Local && boxed.IsBoxed(Local))
        {
            statements.WriteCellType(writer, Local.Type, counterpart);
            return;
        }

        types.WriteVariableType(writer, variable, variable is ILocalSymbol Copied ? Copied.Type : ((IParameterSymbol)variable).Type, counterpart, DeclarationRules.GetLocation(variable));
    }

    private static IMethodSymbol GetActionInvoke(INamedTypeSymbol actionType)
        => actionType.DelegateInvokeMethod ?? throw new System.InvalidOperationException($"The delegate type {actionType.ToDisplayString()} has no Invoke method.");

    // An expression body is an expression statement, or the value of the result for a delegate that returns a value.
    private void WriteLambdaExpressionBody(BodyContext context, IAnonymousFunctionOperation lambda, Counterpart counterpart)
    {
        foreach (IOperation Operation in lambda.Body.Operations)
        {
            if (Operation is IExpressionStatementOperation Statement)
                recovery.RecoverStatement(context, () => assignments.WriteExpressionStatement(context, Statement.Operation, counterpart));
            else if (Operation is IReturnOperation { ReturnedValue: IOperation Value })
                recovery.RecoverStatement(context, () => WriteResultAssignment(context, Value, counterpart));
            else if (Operation is not IReturnOperation { ReturnedValue: null })
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedStatement, $"The body of the lambda {lambda.Syntax} is not supported.", lambda.Syntax.GetLocation());
        }
    }

    // result := <<value>>;
    private void WriteResultAssignment(BodyContext context, IOperation value, Counterpart counterpart)
    {
        DafnyWriter Value = hoister.TranslateValue(context, value);

        context.Writer.WriteText($"{ResultName} := ", counterpart);
        context.Writer.Append(Value);
        context.Writer.Write(";", counterpart);
        context.Writer.WriteLine();
    }
}
