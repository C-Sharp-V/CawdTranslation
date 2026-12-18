namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the null-conditional operators (see the Null-Conditional Operators section of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ConditionalAccessWriter(TypeWriter types, ValueHoister hoister, IValueWriter valueWriter)
{
    // The receivers of the null-conditional operators being translated, which replace their placeholder in the access.
    private readonly Stack<DafnyWriter> ConditionalReceiverStack = new();

    /// <summary>
    /// Writes a null-conditional access: <c>(if &lt;&lt;test&gt;&gt; then &lt;&lt;access&gt;&gt; else &lt;&lt;none&gt;&gt;)</c>, or a hoisted conditional evaluation if the access contains a hoisted part.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="access">The access.</param>
    /// <exception cref="UnsupportedException">The type of the receiver is not supported.</exception>
    public void WriteConditionalAccess(DafnyWriter writer, IConditionalAccessOperation access)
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
            BodyContext Context = hoister.GetCurrentBody(access);
            DafnyWriter Main = Context.Writer;
            string Temporary = Context.CreateTemporary();

            BodyText.WriteTemporary(Context, Temporary, p => types.WriteType(p, Type, Question, access.Syntax.GetLocation()), value: null, Question);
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

    /// <summary>
    /// Writes a null-conditional call of a method that returns <see langword="void"/>: <c>if &lt;&lt;test&gt;&gt; { &lt;&lt;access&gt;&gt;; }</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="access">The access.</param>
    /// <param name="writeAccess">Writes the statement of the access.</param>
    /// <exception cref="UnsupportedException">The type of the receiver is not supported.</exception>
    public void WriteConditionalStatement(BodyContext context, IConditionalAccessOperation access, Action writeAccess)
    {
        Counterpart Question = GetQuestionCounterpart(access);
        DafnyWriter Receiver = TranslateConditionalReceiver(access, out ITypeSymbol ReceiverType);
        DafnyWriter? Test = GetConditionalTest(Receiver, ReceiverType, Question, out DafnyWriter Target);

        void WriteAccess()
        {
            ConditionalReceiverStack.Push(Target);

            try
            {
                writeAccess();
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

    /// <summary>
    /// Writes the receiver of the innermost null-conditional access being translated.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">The receiver in the access.</param>
    public void WriteConditionalReceiver(DafnyWriter writer, IConditionalAccessInstanceOperation instance)
    {
        if (ConditionalReceiverStack.Count == 0)
            throw new InvalidOperationException($"The conditional access {instance.Syntax} has no receiver.");

        writer.Append(ConditionalReceiverStack.Peek());
    }

    private static Counterpart GetQuestionCounterpart(IConditionalAccessOperation access)
        => access.Syntax is ConditionalAccessExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(access.Syntax);

    // The receiver of a null-conditional operator, evaluated once: into a temporary variable if it is not a local variable, a parameter or a constant.
    private DafnyWriter TranslateConditionalReceiver(IConditionalAccessOperation access, out ITypeSymbol receiverType)
    {
        receiverType = OperationRules.GetDeclaredType(access.Operation);

        if (!(receiverType.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Array || TypeRules.IsClosureType(receiverType) || TypeRules.IsNullableValueType(receiverType)))
            throw UnsupportedException.Create(UnsupportedCode.NullConditional, $"The receiver of {access.Syntax} has a type that is not supported.", access.Syntax.GetLocation());

        DafnyWriter Receiver = new();
        valueWriter.WriteValue(Receiver, access.Operation);

        return access.Operation is ILocalReferenceOperation or IParameterReferenceOperation || access.Operation.ConstantValue.HasValue
            ? Receiver
            : hoister.WriteValueTemporary(hoister.GetCurrentBody(access), Receiver, receiverType, Counterpart.Of(access.Operation.Syntax), access.Syntax.GetLocation());
    }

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

    // The access applied to the receiver, converted to the nullable value type of the expression if needed.
    private void WriteAccessValue(DafnyWriter writer, IConditionalAccessOperation access, DafnyWriter target, bool isWrapped, Counterpart counterpart)
    {
        if (isWrapped)
            writer.WriteText("HasValue(", counterpart);

        ConditionalReceiverStack.Push(target);

        try
        {
            valueWriter.WriteValue(writer, access.WhenNotNull);
        }
        finally
        {
            _ = ConditionalReceiverStack.Pop();
        }

        if (isWrapped)
            writer.Write(")", counterpart);
    }

    // The access is hoisted if it contains a hoisted part or a hoisted read, or a nested null-conditional operator whose receiver is evaluated into a temporary
    // variable, which must be evaluated only when the receiver of this operator is not null.
    private bool NeedsConditionalHoisting(IConditionalAccessOperation access)
        => hoister.IsHoistedOperand(access.WhenNotNull) ||
           access.WhenNotNull.DescendantsAndSelf().OfType<IConditionalAccessOperation>().Any(p => p.Operation is not (ILocalReferenceOperation or IParameterReferenceOperation) && !p.Operation.ConstantValue.HasValue);
}
