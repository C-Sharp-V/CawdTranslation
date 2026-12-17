namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Hoists the parts of expressions that Dafny doesn't allow in an expression into statements written before the statement that contains them (see the Call Hoisting section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether an expression contains a part that is hoisted: a call, a creation, a throw expression, a <see langword="switch"/> expression, or an <see langword="is"/> expression with pattern variables.
    /// </summary>
    /// <param name="operation">The operation of the expression.</param>
    /// <returns><see langword="true"/> if a part of the expression is hoisted; otherwise, <see langword="false"/>.</returns>
    public bool NeedsHoisting(IOperation operation)
        => FindHoistedPart(operation, isEffectChecked: false) is not null;

    // The first part of an expression that is hoisted, or, if isEffectChecked is true, that a function cannot contain either: an assignment, an increment, a
    // decrement, or a LINQ call with a lambda that reads mutable state or has an effect, which is a loop in a body.
    private IOperation? FindHoistedPart(IOperation operation, bool isEffectChecked)
        => operation.DescendantsAndSelf().FirstOrDefault(p => IsHoistedCall(p) || p is IThrowOperation or ISwitchExpressionOperation ||
                                                              (p is IIsPatternOperation IsPattern && OperationRules.HasPatternVariables(IsPattern.Pattern)) ||
                                                              (isEffectChecked && IsFunctionExcludedPart(p)));

    private bool IsFunctionExcludedPart(IOperation operation)
        => operation is IAssignmentOperation or IIncrementOrDecrementOperation ||
           (operation is IInvocationOperation Linq && LinqRules.IsLinqMethod(Linq.TargetMethod) && LinqRules.GetLinqLambdas(Linq).Any(IsStatefulLambda));

    // A call or a creation that is hoisted, unless it is in a direct position: not a call of a framework function or of a pure method, or a creation whose
    // constructor is a framework function, nor a read of a pure getter.
    private bool IsHoistedCall(IOperation operation)
        => operation switch
        {
            IInvocationOperation Invocation => LinqRules.IsLinqMethod(Invocation.TargetMethod)
                ? (LinqRules.IsLinqMaterialization(Invocation) && Invocation.Type?.TypeKind != TypeKind.Struct) || IsStatefulLinqCall(Invocation)
                : !TaskRules.IsTaskMember(Invocation.TargetMethod) && !IsFrameworkFunction(Invocation.TargetMethod) && !MemberRules.IsFunctionInvoke(Invocation.TargetMethod) && !MemberRules.IsHasFlag(Invocation.TargetMethod) && !MemberRules.IsEnumIsDefined(Invocation.TargetMethod) && !MemberRules.IsNullableMember(Invocation.TargetMethod) && !MemberRules.IsRecordEqualsCall(Invocation.TargetMethod) && !IsPureMethod(Invocation.TargetMethod),
            IAwaitOperation Await => TaskRules.IsHoistedAwait(Await),
            IDelegateCreationOperation Creation => TypeRules.IsClosureType(Creation.Type),
            IObjectCreationOperation Creation => (Creation.Constructor is not IMethodSymbol Constructor || !IsFrameworkFunction(Constructor)) && !MemberRules.IsExternalValueStringCreation(Creation),
            IArrayCreationOperation => true,
            ICollectionExpressionOperation Collection => Collection.Type?.TypeKind != TypeKind.Struct || TypeRules.IsWritableSpan(Collection.Type),
            IWithOperation With => With.Type?.TypeKind != TypeKind.Struct || HasBypassedPreconditions(With),
            IArrayElementReferenceOperation Element => Element.Indices[0] is IRangeOperation,
            IOperation StackAlloc when OperationRules.IsStackAlloc(StackAlloc) => true,
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } Property => !TaskRules.IsTaskMember(Property.Property) && !MemberRules.IsArrayMember(Property.Property) && !MemberRules.IsNullableMember(Property.Property) && !Property.Property.IsIndexer && !IsPureGetterRead(Getter) && !IsAssignmentTarget(Property),
            _ => false,
        };

    // Whether an operand that is evaluated only under a condition, the right operand of &&, || or ??, a branch of ?: or the access of ?., is hoisted with its
    // condition, in an if statement. It is when it contains a hoisted part, or a read that is hoisted because the expression contains a hoisted call: a read
    // written before the statement would be evaluated even when the condition excludes it, such as text[0] in text.Length > 0 && text[0] != '0' && Call().
    private bool IsHoistedOperand(IOperation operand)
        => NeedsHoisting(operand) || (CurrentBody is { IsHoistingReads: true } && operand.DescendantsAndSelf().Any(IsHoistedRead));

    // An operation that WriteRead can hoist. Some of them, such as a read of a constant field, are never hoisted, which only gives an if statement where it is
    // not needed.
    private bool IsHoistedRead(IOperation operation)
        => operation is IInvocationOperation or IObjectCreationOperation or IPropertyReferenceOperation or IFieldReferenceOperation or IArrayElementReferenceOperation or
                        IImplicitIndexerReferenceOperation or IBinaryOperation { OperatorMethod: not null } or IUnaryOperation { OperatorMethod: not null } or
                        IConversionOperation { OperatorMethod: not null } ||
           (operation is ILocalReferenceOperation Local && IsBoxed(Local.Local));

    private static bool IsAssignmentTarget(IOperation operation)
        => operation.Parent is IAssignmentOperation Assignment && Assignment.Target == operation;

    private BodyContext GetCurrentBody(IOperation operation)
        => CurrentBody ?? throw new InvalidOperationException($"The expression {operation.Syntax} is hoisted outside a body.");

    /// <summary>
    /// Writes the declaration of a temporary variable, with a value or not, or, when the statements of a loop condition are written again at the end of the loop body, its assignment.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="name">The name of the variable.</param>
    /// <param name="writeType">Writes the type of the variable.</param>
    /// <param name="value">The value, or <see langword="null"/> for a declaration without value.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    private static void WriteTemporary(BodyContext context, string name, Action<DafnyWriter> writeType, DafnyWriter? value, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;

        if (context.IsReassigning && value is null)
            return;

        if (!context.IsReassigning)
        {
            Main.Write("var", counterpart);
            Main.WriteSpace();
        }

        Main.Write(name, counterpart);

        if (!context.IsReassigning)
        {
            Main.Write(":", counterpart);
            Main.WriteSpace();
            writeType(Main);
        }

        if (value is not null)
        {
            Main.WriteText(" := ", counterpart);
            Main.Append(value);
        }

        Main.Write(";", counterpart);
        Main.WriteLine();
    }

    // var <<temporary>>: <<type>> := <<value>>;, and a fragment with the temporary variable, which replaces the value.
    private DafnyWriter WriteValueTemporary(BodyContext context, DafnyWriter value, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        string Temporary = context.CreateTemporary();

        WriteTemporary(context, Temporary, p => WriteType(p, type, counterpart, location), value, counterpart);

        DafnyWriter Fragment = new();
        Fragment.Write(Temporary, counterpart);
        return Fragment;
    }

    // var <<temporary>>: bool := <<left>>; if <<temporary>> { <<temporary>> := <<right>>; }, with !<<temporary>> for ||, and for implies, whose temporary starts
    // with !(<<left>>), so that a false left operand gives true without evaluating the right operand.
    private void WriteHoistedLogical(DafnyWriter writer, IBinaryOperation binary)
    {
        BodyContext Context = GetCurrentBody(binary);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(binary.Syntax);
        bool IsImpliesOperator = OperatorRules.IsImplies(binary.OperatorKind);
        DafnyWriter Left = new();

        if (IsImpliesOperator)
            Left.WriteText("!(", WholeCounterpart);

        WriteValue(Left, binary.LeftOperand);

        if (IsImpliesOperator)
            Left.Write(")", WholeCounterpart);

        string Temporary = Context.CreateTemporary();

        WriteTemporary(Context, Temporary, p => p.Write("bool", WholeCounterpart), Left, WholeCounterpart);
        Main.WriteText(binary.OperatorKind == BinaryOperatorKind.ConditionalOr || IsImpliesOperator ? $"if !{Temporary}" : $"if {Temporary}", WholeCounterpart);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, binary.RightOperand, WholeCounterpart);
        writer.Write(Temporary, WholeCounterpart);
    }

    // { <<temporary>> := <<value>>; }, where the statements of the hoisted parts of the value are written in the block.
    private void WriteHoistedAssignmentBlock(DafnyWriter main, string temporary, IOperation value, Counterpart counterpart)
    {
        main.Write("{", counterpart);
        main.WriteLine();
        main.Indent();

        if (OperationRules.StripImplicitConversion(value) is IThrowOperation Throw)
        {
            WriteThrowOperation(GetCurrentBody(value), Throw);
            main.Unindent();
            main.Write("}", counterpart);
            main.WriteLine();
            return;
        }

        DafnyWriter Value = new();
        WriteValue(Value, value);

        main.WriteText($"{temporary} := ", counterpart);
        main.Append(Value);
        main.Write(";", counterpart);
        main.WriteLine();
        main.Unindent();
        main.Write("}", counterpart);
        main.WriteLine();
    }

    // var <<temporary>>: <<type>>; if <<condition>> { <<temporary>> := <<whenTrue>>; } else { <<temporary>> := <<whenFalse>>; }
    private void WriteHoistedConditional(DafnyWriter writer, IConditionalOperation conditional, ConditionalExpressionSyntax syntax)
    {
        BodyContext Context = GetCurrentBody(conditional);
        DafnyWriter Main = Context.Writer;
        Counterpart WholeCounterpart = Counterpart.Of(syntax);
        ITypeSymbol Type = conditional.Type ?? throw new InvalidOperationException($"The conditional expression {syntax} has no type.");
        DafnyWriter Condition = new();

        WriteValue(Condition, conditional.Condition);

        string Temporary = Context.CreateTemporary();

        WriteTemporary(Context, Temporary, p => WriteType(p, Type, WholeCounterpart, syntax.GetLocation()), value: null, WholeCounterpart);
        Main.WriteText("if ", WholeCounterpart);
        Main.Append(Condition);
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, conditional.WhenTrue, Counterpart.Of(syntax.QuestionToken));
        Main.Write("else", Counterpart.Of(syntax.ColonToken));
        Main.WriteLine();
        WriteHoistedAssignmentBlock(Main, Temporary, conditional.WhenFalse ?? throw new InvalidOperationException($"The conditional expression {syntax} has no else part."), Counterpart.Of(syntax.ColonToken));
        writer.Write(Temporary, WholeCounterpart);
    }

    // A field access, a read of a pure getter or a call of a framework function is hoisted when the expression contains a hoisted call or creation, since the call
    // could modify what it reads.
    private void WriteRead(DafnyWriter writer, IOperation operation, Action<DafnyWriter> write)
    {
        if (CurrentBody is not BodyContext Context || !Context.IsHoistingReads)
        {
            write(writer);
            return;
        }

        DafnyWriter Read = new();
        write(Read);

        writer.Append(WriteValueTemporary(Context, Read, OperationRules.GetDeclaredType(operation), Counterpart.Of(operation.Syntax), operation.Syntax.GetLocation()));
    }
}
