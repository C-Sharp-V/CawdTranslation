namespace CSharpV.Cawd.Translation.Analysis;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the calls that C# makes for an operator, which are not invocations in the source.
/// </summary>
internal static class OperatorCalls
{
    /// <summary>
    /// Gets the method that an operator or a conversion calls.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The method, or <see langword="null"/> if the operation calls no operator method.</returns>
    public static IMethodSymbol? FindMethod(IOperation operation)
        => operation switch
        {
            IConversionOperation Conversion => Conversion.OperatorMethod,
            IBinaryOperation Binary => Binary.OperatorMethod,
            IUnaryOperation Unary => Unary.OperatorMethod,
            ICompoundAssignmentOperation Assignment => Assignment.OperatorMethod,
            IIncrementOrDecrementOperation Increment => Increment.OperatorMethod,
            _ => null,
        };
}
