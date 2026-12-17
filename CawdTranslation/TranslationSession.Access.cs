namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates null-conditional operators, indices from the end and ranges, and interpolated strings (see the Null-Conditional Operators, Ranges and Indices
/// From the End, and Interpolated Strings sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The receivers of the null-conditional operators being translated, which replace their placeholder in the access.
    private readonly Stack<DafnyWriter> ConditionalReceiverStack = new();

    // The receiver of a null-conditional operator, evaluated once: into a temporary variable if it is not a local variable, a parameter or a constant.
    private DafnyWriter TranslateConditionalReceiver(IConditionalAccessOperation access, out ITypeSymbol receiverType)
    {
        receiverType = OperationRules.GetDeclaredType(access.Operation);

        if (!(receiverType.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Array || TypeRules.IsClosureType(receiverType) || TypeRules.IsNullableValueType(receiverType)))
            throw UnsupportedException.Create(UnsupportedCode.NullConditional, $"The receiver of {access.Syntax} has a type that is not supported.", access.Syntax.GetLocation());

        DafnyWriter Receiver = new();
        WriteValue(Receiver, access.Operation);

        return access.Operation is ILocalReferenceOperation or IParameterReferenceOperation || access.Operation.ConstantValue.HasValue
            ? Receiver
            : Hoister.WriteValueTemporary(Hoister.GetCurrentBody(access), Receiver, receiverType, Counterpart.Of(access.Operation.Syntax), access.Syntax.GetLocation());
    }

    private static Counterpart GetQuestionCounterpart(IConditionalAccessOperation access)
        => access.Syntax is ConditionalAccessExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(access.Syntax);

    // The test of the receiver, and the value to which the access is applied: r != null and r, or r.HasValue? and r.Value. A receiver that cannot be null has no test.
    private static DafnyWriter? GetConditionalTest(DafnyWriter receiver, ITypeSymbol receiverType, Counterpart counterpart, out DafnyWriter target)
    {
        DafnyWriter Test = new();

        target = new();
        target.Append(receiver);

        if (TypeRules.IsNullableValueType(receiverType) || (TypeRules.IsExternalValueType(receiverType) && TypeRules.CanBeNull(receiverType)))
        {
            target.WriteText(".Value", counterpart);
            Test.Append(receiver);
            Test.WriteText(".HasValue?", counterpart);
            return Test;
        }

        if (!TypeRules.CanBeNull(receiverType))
            return null;

        Test.Append(receiver);
        Test.WriteText(" != null", counterpart);
        return Test;
    }

    // (if <<test>> then <<access>> else <<none>>), or the hoisted conditional evaluation if the access contains a hoisted part.
    private void WriteConditionalAccess(DafnyWriter writer, IConditionalAccessOperation access)
    {
        Counterpart Question = GetQuestionCounterpart(access);
        DafnyWriter Receiver = TranslateConditionalReceiver(access, out ITypeSymbol ReceiverType);
        DafnyWriter? Test = GetConditionalTest(Receiver, ReceiverType, Question, out DafnyWriter Target);
        ITypeSymbol Type = access.Type ?? throw new InvalidOperationException($"The expression {access.Syntax} has no type.");
        bool IsExternal = TypeRules.IsExternalValueType(Type);
        bool IsWrapped = (TypeRules.IsNullableValueType(Type) && !TypeRules.IsNullableValueType(access.WhenNotNull.Type)) || (IsExternal && !NullableWriter.IsNullableExternalValue(access.WhenNotNull));

        if (Test is null)
        {
            WriteAccessValue(writer, access, Target, IsWrapped, Question);
            return;
        }

        string None = TypeRules.IsNullableValueType(Type) || IsExternal ? "NoValue" : "null";

        if (NeedsConditionalHoisting(access))
        {
            BodyContext Context = Hoister.GetCurrentBody(access);
            DafnyWriter Main = Context.Writer;
            string Temporary = Context.CreateTemporary();

            BodyText.WriteTemporary(Context, Temporary, p => Types.WriteType(p, Type, Question, access.Syntax.GetLocation()), value: null, Question);
            Main.WriteText("if ", Question);
            Main.Append(Test);
            Main.WriteLine();
            BodyText.WriteInBlock(Main, Question, () =>
            {
                DafnyWriter Value = new();

                WriteAccessValue(Value, access, Target, IsWrapped, Question);
                Main.WriteText($"{Temporary} := ", Question);
                Main.Append(Value);
                Main.Write(";", Question);
                Main.WriteLine();
            });
            Main.Write("else", Question);
            Main.WriteLine();
            BodyText.WriteInBlock(Main, Question, () =>
            {
                Main.WriteText($"{Temporary} := {None};", Question);
                Main.WriteLine();
            });
            writer.Write(Temporary, Question);
            return;
        }

        writer.WriteText("(if ", Question);
        writer.Append(Test);
        writer.WriteText(" then ", Question);
        WriteAccessValue(writer, access, Target, IsWrapped, Question);
        writer.WriteText($" else {None})", Question);
    }

    // The access is hoisted if it contains a hoisted part or a hoisted read, or a nested null-conditional operator whose receiver is evaluated into a temporary
    // variable, which must be evaluated only when the receiver of this operator is not null.
    private bool NeedsConditionalHoisting(IConditionalAccessOperation access)
        => Hoister.IsHoistedOperand(access.WhenNotNull) ||
           access.WhenNotNull.DescendantsAndSelf().OfType<IConditionalAccessOperation>().Any(p => p.Operation is not (ILocalReferenceOperation or IParameterReferenceOperation) && !p.Operation.ConstantValue.HasValue);

    // The access applied to the receiver, converted to the nullable value type of the expression if needed.
    private void WriteAccessValue(DafnyWriter writer, IConditionalAccessOperation access, DafnyWriter target, bool isWrapped, Counterpart counterpart)
    {
        if (isWrapped)
            writer.WriteText("HasValue(", counterpart);

        ConditionalReceiverStack.Push(target);

        try
        {
            WriteValue(writer, access.WhenNotNull);
        }
        finally
        {
            _ = ConditionalReceiverStack.Pop();
        }

        if (isWrapped)
            writer.Write(")", counterpart);
    }

    // if <<test>> { <<access>>; }, for a null-conditional call of a method that returns void.
    private void WriteConditionalStatement(BodyContext context, IConditionalAccessOperation access, Counterpart semicolon)
    {
        Counterpart Question = GetQuestionCounterpart(access);
        DafnyWriter Receiver = TranslateConditionalReceiver(access, out ITypeSymbol ReceiverType);
        DafnyWriter? Test = GetConditionalTest(Receiver, ReceiverType, Question, out DafnyWriter Target);

        void WriteAccess()
        {
            ConditionalReceiverStack.Push(Target);

            try
            {
                WriteExpressionStatement(context, access.WhenNotNull, semicolon);
            }
            finally
            {
                _ = ConditionalReceiverStack.Pop();
            }
        }

        if (Test is null)
        {
            WriteAccess();
            return;
        }

        context.Writer.WriteText("if ", Question);
        context.Writer.Append(Test);
        context.Writer.WriteLine();
        BodyText.WriteInBlock(context.Writer, Question, WriteAccess);
    }

    private void WriteConditionalReceiver(DafnyWriter writer, IConditionalAccessInstanceOperation instance)
    {
        if (ConditionalReceiverStack.Count == 0)
            throw new InvalidOperationException($"The conditional access {instance.Syntax} has no receiver.");

        writer.Append(ConditionalReceiverStack.Peek());
    }
}
