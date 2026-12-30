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

        WriteComparisonGuard(context, invocation);
        return true;
    }

    /// <summary>
    /// Writes the assertion of an argument guard in the body of a function: that of a throw helper, or <c>assert !(&lt;&lt;condition&gt;&gt;);</c> for an <see langword="if"/> statement that throws an argument exception.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The accessor or the method of the function.</param>
    /// <param name="guard">The statement.</param>
    /// <exception cref="UnsupportedException">The guard is not supported.</exception>
    public void WriteFunctionGuard(DafnyWriter writer, IMethodSymbol member, StatementSyntax guard)
    {
        // Nothing is hoisted from the guards of a function, so the context is only that of the writer.
        BodyContext Context = new(writer, member, isThrowing: false, []);

        if (guard is ExpressionStatementSyntax Statement)
        {
            if (WriteArgumentGuard(Context, sources.GetOperation<IInvocationOperation>(Statement.Expression)))
                BodyText.EndStatement(writer, Counterpart.Of(Statement.SemicolonToken));
        }
        else if (guard is IfStatementSyntax If && GuardRules.GetGuardThrow(If.Statement) is ThrowStatementSyntax Throw && !GuardRules.IsNeverNullGuard(If, sources))
        {
            Counterpart ThrowCounterpart = Counterpart.Of(Throw.ThrowKeyword);

            writer.WriteText("assert !(", ThrowCounterpart);
            writer.Append(hoister.TranslateValue(Context, sources.GetOperation<IOperation>(If.Condition)));
            writer.Write(")", ThrowCounterpart);
            BodyText.EndStatement(writer, Counterpart.Of(Throw.SemicolonToken));
        }
    }

    // assert <<condition>>, where the values are converted to the type that the helper compares, and y is the second argument of the call or zero.
    private void WriteComparisonGuard(BodyContext context, IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod;
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        Location CallLocation = invocation.Syntax.GetLocation();

        if (!GuardRules.ComparisonGuardTable.TryGetValue(Method.Name, out (string Operator, string? Constant) Guard) || GetComparedType(Method) is not INamedTypeSymbol ComparedType)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, GetUnsupportedComparison(invocation), CallLocation);

        DafnyWriter Left = hoister.TranslateValue(context, GetArgument(invocation, 0));
        DafnyWriter Right = new();

        if (Guard.Constant is string Constant)
            Right.WriteText(GetZero(ComparedType, Constant), CallCounterpart);
        else
            Right = hoister.TranslateValue(context, GetArgument(invocation, 1));

        DafnyWriter Condition = new();

        if (TypeRules.IsFloatType(ComparedType))
            WriteFloatComparison(Condition, ComparedType, Left, Guard.Operator, Right, isWithZero: Guard.Constant is not null, CallCounterpart, CallLocation);
        else if (TypeRules.IsSimpleEquality(ComparedType))
            WriteOperator(Condition, Left, Guard.Operator, Right, CallCounterpart);
        else
            WriteOperatorFunction(Condition, ComparedType, Left, Guard.Operator, Right, CallCounterpart, CallLocation);

        context.Writer.WriteText("assert ", CallCounterpart);
        context.Writer.Append(Condition);
    }

    // The type of the values that a throw helper of ArgumentOutOfRangeException compares, or null if it is not supported.
    private static INamedTypeSymbol? GetComparedType(IMethodSymbol method)
        => AttributeRules.GetFullName(GuardRules.GetGuardClass(method)) == GuardRules.ArgumentOutOfRangeExceptionName &&
           method.Parameters[0].Type is INamedTypeSymbol Type &&
           GuardRules.IsGuardOperandType(Type, method.Name)
            ? Type
            : null;

    private static string GetZero(INamedTypeSymbol type, string constant)
        => TypeRules.IsFloatType(type) ? ValueText.FormatFloat(0, TypeRules.GetFloatSize(type)) :
           TypeRules.IsDecimalType(type) ? ValueText.FormatDecimal(0) :
           constant;

    private static string GetUnsupportedComparison(IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod;
        string Message = $"The throw helper {GuardRules.GetGuardClass(Method).Name}.{Method.Name} is not supported with these arguments.";

        return Method.Name == GuardRules.ThrowIfNegativeName && (TypeRules.IsFloatType(Method.Parameters[0].Type) || TypeRules.IsDecimalType(Method.Parameters[0].Type))
            ? $"{Message} It throws for negative zero: use ThrowIfLessThan({GetArgument(invocation, 0).Syntax}, 0)."
            : Message;
    }

    private static void WriteOperator(DafnyWriter writer, DafnyWriter left, string comparison, DafnyWriter right, Counterpart counterpart)
    {
        writer.Write("(", counterpart);
        writer.Append(left);
        writer.WriteText($" {comparison} ", counterpart);
        writer.Append(right);
        writer.Write(")", counterpart);
    }

    // .NET compares two floating-point values with Equals and CompareTo, for which NaN is equal to itself and less than the other values, and a value with zero with the operators.
    private void WriteFloatComparison(DafnyWriter writer, INamedTypeSymbol type, DafnyWriter left, string comparison, DafnyWriter right, bool isWithZero, Counterpart counterpart, Location location)
    {
        if (isWithZero)
        {
            writer.WriteText(comparison == "!=" ? "FloatNotEqual(" : "FloatGreater(", counterpart);
            writer.Append(left);
            writer.WriteText(", ", counterpart);
            writer.Append(right);
            writer.Write(")", counterpart);
        }
        else if (comparison is "==" or "!=")
        {
            WriteOperator(writer, left, comparison, right, counterpart);
        }
        else
        {
            IMethodSymbol CompareTo = GetFrameworkFunction(type, "CompareTo", location);

            writer.Write("(", counterpart);
            writer.Append(left);
            writer.WriteText($".{names.GetName(IdentifierKind.Method, names.GetMethodSignature(CompareTo), CompareTo.Name, location)}(", counterpart);
            writer.Append(right);
            writer.WriteText($") {comparison} 0)", counterpart);
        }
    }

    // <<#type>>.<<#operator>>(<<x>>, <<y>>), with the operator of a type of .NET that the framework declares as a function.
    private void WriteOperatorFunction(DafnyWriter writer, INamedTypeSymbol type, DafnyWriter left, string comparison, DafnyWriter right, Counterpart counterpart, Location location)
    {
        IMethodSymbol Function = GetFrameworkFunction(type, OperatorRules.ComparisonMethodTable[comparison], location);

        parts.WriteStaticFunctionCall(writer, type, Function, [p => p.Append(left), p => p.Append(right)], counterpart, location);
    }

    // The function of a type that compares only values of this type.
    private IMethodSymbol GetFrameworkFunction(INamedTypeSymbol type, string name, Location location)
        => type.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.All(q => q.Type.Equals(type, SymbolEqualityComparer.Default))) is IMethodSymbol Function && framework.IsFunction(Function, out _)
            ? Function
            : throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The throw helper needs the framework function {name} of {type.ToDisplayString()}.", location);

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
        string Name = names.GetName(IdentifierKind.Method, names.GetMethodSignature(Function), Function.Name, location);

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
