namespace CSharpV.Cawd.Translation.Statements;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates argument guards to assertions (see the Argument Guards section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
internal sealed class GuardWriter(FrameworkDescription framework, SourceCompilations sources, DafnyNames names, ValueHoister hoister, CallParts parts, EqualityWriter equalities)
{
    /// <summary>
    /// Writes <c>assert &lt;&lt;condition&gt;&gt;</c> for a call of a throw helper of an argument exception, without the ending semicolon.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="invocation">The call.</param>
    /// <returns><see langword="true"/> if the assertion is written; <see langword="false"/> if the translation is empty, since the condition always holds.</returns>
    public bool WriteArgumentGuard(BodyContext context, IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod;
        Location CallLocation = invocation.Syntax.GetLocation();
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        IOperation X = OperationRules.StripImplicitConversion(GetArgument(invocation, 0));
        string ClassName = AttributeRules.GetFullName(GuardRules.GetGuardClass(Method));

        if (Method.Name == GuardRules.ThrowIfNullName && ClassName == GuardRules.ArgumentNullExceptionName)
            return WriteNullGuard(context, X, CallCounterpart, CallLocation);

        if (Method.Name is GuardRules.ThrowIfNullOrEmptyName or GuardRules.ThrowIfNullOrWhiteSpaceName && ClassName == TypeRules.ArgumentExceptionName)
        {
            WriteStringGuard(context, X, Method.Name == GuardRules.ThrowIfNullOrEmptyName, CallCounterpart, CallLocation);
            return true;
        }

        WriteComparisonGuard(context, invocation, X);
        return true;
    }

    /// <summary>
    /// Gets whether a statement throws if a parameter or a local variable is <see langword="null"/>, while its type cannot be <see langword="null"/>: its translation is empty, since the condition never holds.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns><see langword="true"/> if the translation of the statement is empty; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// if (x is null) throw e;, or with x == null, where x is a parameter or a local variable whose type cannot be null: the translation is empty, as for
    /// ThrowIfNull, since the condition never holds.
    /// </remarks>
    public bool IsNeverNullGuard(IfStatementSyntax statement)
        => statement.Else is null &&
           GuardRules.GetGuardThrow(statement.Statement) is not null &&
           GetNullTestedOperand(statement.Condition) is IOperation Tested &&
           OperationRules.StripImplicitConversion(Tested) is IOperation Operand and (IParameterReferenceOperation or ILocalReferenceOperation) &&
           TypeRules.IsNeverNull(OperationRules.GetDeclaredType(Operand));

    // The operand compared with null by a condition, or null for another condition.
    private IOperation? GetNullTestedOperand(ExpressionSyntax condition)
        => sources.GetOperation<IOperation>(condition) switch
        {
            IIsPatternOperation { Pattern: IConstantPatternOperation { Value.ConstantValue: { HasValue: true, Value: null } } } IsPattern => IsPattern.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.RightOperand.ConstantValue is { HasValue: true, Value: null } => Binary.LeftOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.LeftOperand.ConstantValue is { HasValue: true, Value: null } => Binary.RightOperand,
            _ => null,
        };

    // assert (<<x>> <<operator>> <<y>>), where y is the second argument of the call or a constant.
    private void WriteComparisonGuard(BodyContext context, IInvocationOperation invocation, IOperation x)
    {
        IMethodSymbol Method = invocation.TargetMethod;
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);

        if (!GuardRules.ComparisonGuardTable.TryGetValue(Method.Name, out (string Operator, string? Constant) Guard) || !IsComparisonGuardSupported(Method, x.Type, Guard.Operator, Guard.Constant))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The throw helper {GuardRules.GetGuardClass(Method).Name}.{Method.Name} is not supported with these arguments.", invocation.Syntax.GetLocation());

        DafnyWriter Left = hoister.TranslateValue(context, x);
        DafnyWriter Right = new();

        if (Guard.Constant is string Constant)
            Right.Write(Constant, CallCounterpart);
        else
            Right = hoister.TranslateValue(context, OperationRules.StripImplicitConversion(GetArgument(invocation, 1)));

        DafnyWriter Writer = context.Writer;

        Writer.WriteText("assert (", CallCounterpart);
        Writer.Append(Left);
        Writer.WriteText($" {Guard.Operator} ", CallCounterpart);
        Writer.Append(Right);
        Writer.Write(")", CallCounterpart);
    }

    private static bool IsComparisonGuardSupported(IMethodSymbol method, ITypeSymbol? type, string comparison, string? constant)
        => AttributeRules.GetFullName(GuardRules.GetGuardClass(method)) == GuardRules.ArgumentOutOfRangeExceptionName &&
           type is not null &&
           GuardRules.IsGuardOperandType(type, isOrdered: comparison is not ("==" or "!=") || constant is not null);

    private static IOperation GetArgument(IInvocationOperation invocation, int ordinal)
        => invocation.Arguments.First(p => p.Parameter?.Ordinal == ordinal).Value;

    // assert x != null;, or assert x.HasValue?; for a nullable value type. The translation is empty if x cannot be null. A closure type is a trait, as a class,
    // and a Func value is a function value, which is never null.
    private bool WriteNullGuard(BodyContext context, IOperation x, Counterpart counterpart, Location location)
    {
        ITypeSymbol? Type = x.Type;

        // mpq_t and mpz_t are Nullable values if their declared type can be null, and are never null otherwise.
        if (TypeRules.IsExternalValueType(Type) && !TypeRules.CanBeNull(OperationRules.GetDeclaredType(x)))
            return false;

        bool IsNullableValue = Type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || TypeRules.IsExternalValueType(Type);

        if (Type is null || !(IsNullableValue || IsReferenceGuardType(Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The argument {x.Syntax} of ThrowIfNull has a type that is not supported.", location);

        if (TypeRules.IsFuncType(Type) || (!IsNullableValue && !TypeRules.CanBeNull(Type)))
            return false;

        WriteNotNullAssertion(context, x, Type, IsNullableValue, counterpart, location);
        return true;
    }

    private void WriteNotNullAssertion(BodyContext context, IOperation x, ITypeSymbol type, bool isNullableValue, Counterpart counterpart, Location location)
    {
        DafnyWriter Value = hoister.TranslateValue(context, x);
        DafnyWriter Writer = context.Writer;

        Writer.WriteText("assert ", counterpart);

        if (isNullableValue)
        {
            Writer.Append(Value);
            Writer.WriteText(".HasValue?", counterpart);
        }
        else if (type.SpecialType == SpecialType.System_String)
        {
            equalities.WriteStringFunction(Writer, (INamedTypeSymbol)type, OperatorRules.InequalityOperatorName, p => p.Append(Value), p => p.Write("null", counterpart), counterpart, location, x.Syntax.ToString());
        }
        else
        {
            Writer.Write("(", counterpart);
            Writer.Append(Value);
            Writer.WriteText(" != null)", counterpart);
        }
    }

    // Whether a type is not a nullable value type, and is accepted by ThrowIfNull.
    private static bool IsReferenceGuardType(ITypeSymbol type)
        => TypeRules.IsClosureType(type) || TypeRules.IsFuncType(type) || type.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Array;

    // assert x != null && x.Length > 0, or assert !string.IsNullOrWhiteSpace(x), with the framework functions of System.String.
    private void WriteStringGuard(BodyContext context, IOperation x, bool isNullOrEmpty, Counterpart counterpart, Location location)
    {
        if (x.Type is not INamedTypeSymbol { SpecialType: SpecialType.System_String } StringType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The argument {x.Syntax} of the throw helper is not a string.", location);

        string FunctionName = isNullOrEmpty ? "get_Length" : "IsNullOrWhiteSpace";
        IMethodSymbol? Function = isNullOrEmpty
            ? StringType.GetMembers("Length").OfType<IPropertySymbol>().FirstOrDefault()?.GetMethod
            : StringType.GetMembers(FunctionName).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.Length == 1);

        if (Function is null || !framework.IsFunction(Function, out _))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The throw helper needs the framework function {FunctionName} of System.String.", location);

        DafnyWriter Value = hoister.TranslateValue(context, x);
        DafnyWriter Writer = context.Writer;
        string Name = names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Function)), Function.Name, location);

        Writer.WriteText("assert ", counterpart);

        if (isNullOrEmpty)
        {
            Writer.Write("(", counterpart);
            equalities.WriteStringFunction(Writer, StringType, OperatorRules.InequalityOperatorName, p => p.Append(Value), p => p.Write("null", counterpart), counterpart, location, x.Syntax.ToString());
            Writer.WriteText(" && (", counterpart);
            Writer.Append(Value);
            Writer.WriteText($".{Name}() > 0))", counterpart);
        }
        else
        {
            Writer.Write("!", counterpart);
            parts.WriteStaticPrefix(Writer, StringType, counterpart, location);
            Writer.Write(Name, counterpart);
            Writer.Write("(", counterpart);
            Writer.Append(Value);
            Writer.Write(")", counterpart);
        }
    }
}
