namespace CSharpV.Cawd.Translation;

using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates expressions (see the Expressions section of the specification). In this version of the implementation, only constants, parameters and expressions without hoisted parts are translated.
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Writes the translation of an expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="expression">The expression.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    /// <exception cref="InvalidOperationException">The expression has hoisted parts, outside a body.</exception>
    public void WriteExpression(DafnyWriter writer, ExpressionSyntax expression)
    {
        SemanticModel Model = GetSemanticModel(expression.SyntaxTree);
        Counterpart ExpressionCounterpart = Counterpart.Of(expression);

        if (TryWriteConstant(writer, expression, Model, ExpressionCounterpart))
            return;

        if (expression is IdentifierNameSyntax && Model.GetSymbolInfo(expression).Symbol is IParameterSymbol Parameter)
        {
            writer.Write(GetParameterName(Parameter), ExpressionCounterpart);
            return;
        }

        if (Model.GetOperation(expression) is IOperation Operation && GetConvertedOperation(Operation) is IOperation Converted && !NeedsHoisting(Converted))
        {
            WriteValue(writer, Converted);
            return;
        }

        throw new InvalidOperationException($"The expression {expression} has hoisted parts, but is not in a body.");
    }

    /// <summary>
    /// Translates an expression into a fragment. In a body, such as the first phase of a constructor, its calls and creations are hoisted into temporary
    /// variables, written to the body first.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    /// <exception cref="InvalidOperationException">The expression has hoisted parts, outside a body.</exception>
    private DafnyWriter TranslateExpression(ExpressionSyntax expression)
    {
        if (CurrentBody is BodyContext Context &&
            GetSemanticModel(expression.SyntaxTree).GetOperation(expression) is IOperation Operation &&
            GetConvertedOperation(Operation) is IOperation Converted &&
            NeedsHoisting(Converted))
        {
            // Dafny doesn't allow the result of a method call to be assigned to a field before new;, so calls are always hoisted into temporary variables.
            return TranslateValue(Context, Converted, isDirect: false);
        }

        DafnyWriter Fragment = new();

        WriteExpression(Fragment, expression);
        return Fragment;
    }

    // The operation of an expression, with the implicit conversions to its target type, such as the conversion of a lambda to a Func type.
    private static IOperation GetConvertedOperation(IOperation operation)
        => operation.Parent is IConversionOperation or IDelegateCreationOperation && operation.Parent.IsImplicit && operation.Parent.Syntax == operation.Syntax
            ? GetConvertedOperation(operation.Parent)
            : operation;

    /// <summary>
    /// Gets whether an expression is a constant or a parameter, which are the values of phase one facts.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns><see langword="true"/> if the expression is a constant or a parameter; otherwise, <see langword="false"/>.</returns>
    public bool IsConstantOrParameter(ExpressionSyntax expression)
    {
        SemanticModel Model = GetSemanticModel(expression.SyntaxTree);

        return Model.GetConstantValue(expression).HasValue ||
               (expression is IdentifierNameSyntax && Model.GetSymbolInfo(expression).Symbol is IParameterSymbol);
    }

    /// <summary>
    /// Gets the name of a parameter of a method or a constructor: the hash of the documentation comment ID of the method, followed by its name.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>The name.</returns>
    public string GetParameterName(IParameterSymbol parameter)
    {
        // The receiver of an extension block is the first parameter of the implementation method of the member being written.
        IParameterSymbol Named = parameter.ContainingSymbol is INamedTypeSymbol { IsExtension: true } ? GetImplementationReceiver(parameter) : parameter;

        return GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(GetContainerId(Named.ContainingSymbol), Named.Name), Named.Name, GetLocation(parameter));
    }

    private static bool TryWriteConstant(DafnyWriter writer, ExpressionSyntax expression, SemanticModel model, Counterpart counterpart)
    {
        Optional<object?> Constant = model.GetConstantValue(expression);

        if (!Constant.HasValue)
            return false;

        // A constant converted to float or double, such as 1 in double d = 1;, has the value of the converted type.
        ITypeSymbol? ConvertedType = model.GetTypeInfo(expression).ConvertedType;
        object? Value = Constant.Value is not null and not string and not bool && ConvertedType?.SpecialType is SpecialType.System_Single or SpecialType.System_Double
            ? (ConvertedType.SpecialType == SpecialType.System_Single ? Convert.ToSingle(Constant.Value, CultureInfo.InvariantCulture) : Convert.ToDouble(Constant.Value, CultureInfo.InvariantCulture))
            : Constant.Value;

        writer.WriteText(Value is null && IsExternalValueType(ConvertedType) ? "NoValue" : FormatConstant(Value), counterpart);
        return true;
    }

    // A negative integer is enclosed in parentheses, a char is its UTF-16 code unit, a string is the sequence of its code units, and a float or a double is a
    // literal of the model.
    private static string FormatConstant(object? value)
        => value switch
        {
            null => "null",
            bool Boolean => Boolean ? "true" : "false",
            char Character => ((int)Character).ToString(CultureInfo.InvariantCulture),
            string Text => $"StringLiteral([{string.Join(", ", Text.Select(p => ((int)p).ToString(CultureInfo.InvariantCulture)))}])",
            double Double => FormatFloat(Double, "64"),
            float Single => FormatFloat(Single, "32"),
            IFormattable Number when Number.ToString(null, CultureInfo.InvariantCulture) is string Digits => Digits[0] == '-' ? $"({Digits})" : Digits,
            _ => throw new InvalidOperationException($"The constant {value} has a type that is not supported."),
        };
}
