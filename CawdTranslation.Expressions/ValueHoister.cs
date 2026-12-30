namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the values of expressions in a body, and hoists the parts that Dafny doesn't allow in an expression into statements written before the statement that contains them (see the Call Hoisting section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ValueHoister(SourceCompilations sources, DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, BoxedVariables boxed, TranslationState state, IValueWriter valueWriter)
{
    /// <summary>
    /// Translates the value of an expression into a fragment. The statements of its hoisted parts are written to the body first.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="operation">The operation of the expression.</param>
    /// <param name="isDirect">Whether the expression is in a direct position, where a call or a creation is translated in place.</param>
    /// <param name="write">Writes the expression, or <see langword="null"/> to write its value.</param>
    /// <returns>The fragment.</returns>
    public DafnyWriter TranslateValue(BodyContext context, IOperation operation, bool isDirect = false, Action<DafnyWriter>? write = null)
    {
        DafnyWriter Fragment = new();
        IOperation? PreviousDirect = context.DirectOperation;
        bool WasHoistingReads = context.IsHoistingReads;

        IOperation? Direct = isDirect ? StripNoOpConversion(TaskRules.StripTaskWrappers(operation)) : null;

        context.DirectOperation = Direct;
        context.IsHoistingReads = operation.DescendantsAndSelf().Any(p => analysis.IsHoistedCall(p) && !(p == Direct && !IsAlwaysHoisted(p)));

        try
        {
            DeclarePatternVariables(context, operation);

            if (write is null)
                valueWriter.WriteValue(Fragment, operation);
            else
                write(Fragment);
        }
        finally
        {
            context.DirectOperation = PreviousDirect;
            context.IsHoistingReads = WasHoistingReads;
        }

        return Fragment;
    }

    /// <summary>
    /// Gets the context of the body being written, where the parts of an expression are hoisted.
    /// </summary>
    /// <param name="operation">The expression.</param>
    /// <returns>The context.</returns>
    /// <exception cref="InvalidOperationException">The expression is outside a body.</exception>
    public BodyContext GetCurrentBody(IOperation operation)
        => state.CurrentBody ?? throw new InvalidOperationException($"The expression {operation.Syntax} is hoisted outside a body.");

    /// <summary>
    /// Writes the declaration of a temporary variable that has a value, <c>var &lt;&lt;temporary&gt;&gt;: &lt;&lt;type&gt;&gt; := &lt;&lt;value&gt;&gt;;</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The type of the value.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns>A fragment with the temporary variable, which replaces the value.</returns>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public DafnyWriter WriteValueTemporary(BodyContext context, DafnyWriter value, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        string Temporary = context.CreateTemporary();

        BodyText.WriteTemporary(context, Temporary, p => types.WriteType(p, type, counterpart, location), value, counterpart);

        DafnyWriter Fragment = new();
        Fragment.Write(Temporary, counterpart);
        return Fragment;
    }

    /// <summary>
    /// Writes a field access, a read of a pure getter or a call of a framework function. It is hoisted when the expression contains a hoisted call or creation, since the call could modify what it reads.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The read.</param>
    /// <param name="write">Writes the read.</param>
    /// <exception cref="UnsupportedException">The type of the read is not supported.</exception>
    public void WriteRead(DafnyWriter writer, IOperation operation, Action<DafnyWriter> write)
    {
        if (state.CurrentBody is not BodyContext Context || !Context.IsHoistingReads)
        {
            write(writer);
            return;
        }

        DafnyWriter Read = new();
        write(Read);

        writer.Append(WriteValueTemporary(Context, Read, OperationRules.GetDeclaredType(operation), Counterpart.Of(operation.Syntax), operation.Syntax.GetLocation()));
    }

    /// <summary>
    /// Gets whether an operand that is evaluated only under a condition, such as the right operand of a logical operator, a branch of a conditional expression or the access of a conditional access, is hoisted with its condition, in an <see langword="if"/> statement.
    /// </summary>
    /// <param name="operand">The operand.</param>
    /// <returns><see langword="true"/> if the operand is hoisted with its condition; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// It is when it contains a hoisted part, or a read that is hoisted because the expression contains a hoisted call: a read written before the statement would be
    /// evaluated even when the condition excludes it, such as <c>text[0]</c> in <c>text.Length &gt; 0 &amp;&amp; text[0] != '0' &amp;&amp; Call()</c>.
    /// </remarks>
    public bool IsHoistedOperand(IOperation operand)
        => analysis.NeedsHoisting(operand) || (state.CurrentBody is { IsHoistingReads: true } && operand.DescendantsAndSelf().Any(IsHoistedRead));

    /// <summary>
    /// Writes the declaration of a pattern variable or an <see langword="out"/> variable, <c>var &lt;&lt;#name&gt;&gt;: &lt;&lt;type&gt;&gt;;</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="local">The variable.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">The type of the variable is not supported.</exception>
    public void DeclarePatternVariable(BodyContext context, ILocalSymbol local, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;

        if (context.IsReassigning)
            return;

        Writer.Write("var", counterpart);
        Writer.WriteSpace();
        Writer.Write(names.GetLocalName(local), counterpart);
        Writer.Write(":", counterpart);
        Writer.WriteSpace();
        types.WriteType(Writer, local.Type, counterpart, DeclarationRules.GetLocation(local));
        Writer.Write(";", counterpart);
        Writer.WriteLine();
    }

    /// <summary>
    /// Translates an expression into a fragment. In a body, such as the first phase of a constructor, its calls and creations are hoisted into temporary
    /// variables, written to the body first.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    /// <exception cref="InvalidOperationException">The expression has hoisted parts, outside a body.</exception>
    public DafnyWriter TranslateExpression(ExpressionSyntax expression)
    {
        if (state.CurrentBody is BodyContext Context &&
            sources.FindOperation(expression) is IOperation Operation &&
            OperationRules.GetConvertedOperation(Operation) is IOperation Converted &&
            analysis.NeedsHoisting(Converted))
        {
            // Dafny doesn't allow the result of a method call to be assigned to a field before new;, so calls are always hoisted into temporary variables.
            return TranslateValue(Context, Converted, isDirect: false);
        }

        DafnyWriter Fragment = new();

        WriteExpression(Fragment, expression);
        return Fragment;
    }

    private void WriteExpression(DafnyWriter writer, ExpressionSyntax expression)
    {
        SemanticModel Model = sources.GetSemanticModel(expression.SyntaxTree);
        Counterpart ExpressionCounterpart = Counterpart.Of(expression);

        if (TryWriteConstant(writer, expression, Model, ExpressionCounterpart))
            return;

        if (expression is IdentifierNameSyntax && Model.GetSymbolInfo(expression).Symbol is IParameterSymbol Parameter)
        {
            writer.Write(names.GetParameterName(Parameter), ExpressionCounterpart);
            return;
        }

        if (sources.FindOperation(expression) is IOperation Operation && OperationRules.GetConvertedOperation(Operation) is IOperation Converted && !analysis.NeedsHoisting(Converted))
        {
            valueWriter.WriteValue(writer, Converted);
            return;
        }

        throw new InvalidOperationException($"The expression {expression} has hoisted parts, but is not in a body.");
    }

    // An operation that WriteRead can hoist. Some of them, such as a read of a constant field, are never hoisted, which only gives an if statement where it is
    // not needed.
    private bool IsHoistedRead(IOperation operation)
        => operation is IInvocationOperation or IObjectCreationOperation or IPropertyReferenceOperation or IFieldReferenceOperation or IArrayElementReferenceOperation or
                        IImplicitIndexerReferenceOperation or IBinaryOperation { OperatorMethod: not null } or IUnaryOperation { OperatorMethod: not null } or
                        IConversionOperation { OperatorMethod: not null } ||
           (operation is ILocalReferenceOperation Local && boxed.IsBoxed(Local.Local));

    // A conversion to the type of its operand, such as that of a target-typed new(), doesn't change the value.
    private static IOperation StripNoOpConversion(IOperation operation)
        => operation is IConversionOperation Conversion && Conversion.Operand.Type is ITypeSymbol Type && Type.Equals(Conversion.Type, SymbolEqualityComparer.Default)
            ? StripNoOpConversion(Conversion.Operand)
            : operation;

    // A call of a method that can throw is hoisted even in a direct position.
    private bool IsAlwaysHoisted(IOperation operation)
        => operation switch
        {
            IInvocationOperation Frozen when LinqRules.IsFrozenCreation(Frozen.TargetMethod) => analysis.CanThrow(Frozen.TargetMethod),
            IInvocationOperation Invocation => !members.IsFrameworkFunction(Invocation.TargetMethod) && !MemberRules.IsFunctionInvoke(Invocation.TargetMethod) && !LinqRules.IsLinqMethod(Invocation.TargetMethod) && (OperationRules.HasReferenceArguments(Invocation) || analysis.CanThrow(members.ResolveCalled(Invocation))),
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } Property => analysis.CanThrow(members.ResolveMember(Getter, Property.Syntax.GetLocation())),
            IObjectCreationOperation { Initializer: not null } => true,
            _ => false,
        };

    // var <<#name>>: <<type>>; for each pattern variable and each out variable of an expression, written before the statement that contains it, since such a
    // variable is in scope in the enclosing block. The pattern variables of switch sections are declared by the switch statement.
    private void DeclarePatternVariables(BodyContext context, IOperation operation)
    {
        foreach (IDeclarationPatternOperation Pattern in operation.DescendantsAndSelf().OfType<IDeclarationPatternOperation>())
            if (Pattern.DeclaredSymbol is ILocalSymbol Local)
                DeclarePatternVariable(context, Local, Counterpart.Of(Pattern.Syntax));

        foreach (IRecursivePatternOperation Pattern in operation.DescendantsAndSelf().OfType<IRecursivePatternOperation>())
            if (Pattern.DeclaredSymbol is ILocalSymbol Local)
                DeclarePatternVariable(context, Local, Counterpart.Of(Pattern.Syntax));

        foreach (IDeclarationExpressionOperation Declaration in operation.DescendantsAndSelf().OfType<IDeclarationExpressionOperation>())
            if (Declaration.Expression is ILocalReferenceOperation Reference && Declaration.Parent is IArgumentOperation)
                DeclarePatternVariable(context, Reference.Local, Counterpart.Of(Declaration.Syntax));
    }

    private static bool TryWriteConstant(DafnyWriter writer, ExpressionSyntax expression, SemanticModel model, Counterpart counterpart)
    {
        Optional<object?> Constant = model.GetConstantValue(expression);

        if (!Constant.HasValue)
            return false;

        ITypeSymbol? ConvertedType = model.GetTypeInfo(expression).ConvertedType;

        // The conversion of a constant to a nullable value type is written as for any other value.
        if (ConvertedType?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            return false;

        object? Value = ConvertConstant(Constant.Value, ConvertedType);

        writer.WriteText(Value is null && TypeRules.IsExternalValueType(ConvertedType) ? "NoValue" : ValueText.FormatConstant(Value), counterpart);
        return true;
    }

    // A constant converted to float, double or decimal, such as 1 in double d = 1;, has the value of the converted type. The float is boxed as a float, rather than
    // as the double that a conditional expression of a float and a double would give.
    private static object? ConvertConstant(object? value, ITypeSymbol? convertedType)
        => value is null or string or bool ? value :
           convertedType?.SpecialType == SpecialType.System_Single ? Convert.ToSingle(value, CultureInfo.InvariantCulture) :
           convertedType?.SpecialType == SpecialType.System_Double ? Convert.ToDouble(value, CultureInfo.InvariantCulture) :
           convertedType?.SpecialType == SpecialType.System_Decimal ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) :
           value;
}
