namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the static throw helpers of the argument exceptions to the assertion of the condition that they check (see the Argument Guards section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string GuardPrefix = "ThrowIf";
    private const string ThrowIfNullName = "ThrowIfNull";
    private const string ThrowIfNullOrEmptyName = "ThrowIfNullOrEmpty";
    private const string ThrowIfNullOrWhiteSpaceName = "ThrowIfNullOrWhiteSpace";
    private const string ArgumentNullExceptionName = "System.ArgumentNullException";
    private const string ArgumentOutOfRangeExceptionName = "System.ArgumentOutOfRangeException";
    private const string CallerArgumentExpressionName = "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute";

    private static readonly ImmutableHashSet<string> GuardClassSet = ImmutableHashSet.Create(StringComparer.Ordinal, ArgumentNullExceptionName, ArgumentExceptionName, ArgumentOutOfRangeExceptionName);

    // The asserted condition of the comparison helpers of ArgumentOutOfRangeException: the operator, and the constant compared with x, or null if x is compared with y.
    private static readonly ImmutableDictionary<string, (string Operator, string? Constant)> ComparisonGuardTable = new Dictionary<string, (string Operator, string? Constant)>
    {
        ["ThrowIfZero"] = ("!=", "0"),
        ["ThrowIfNegative"] = (">=", "0"),
        ["ThrowIfNegativeOrZero"] = (">", "0"),
        ["ThrowIfEqual"] = ("!=", null),
        ["ThrowIfNotEqual"] = ("==", null),
        ["ThrowIfGreaterThan"] = ("<=", null),
        ["ThrowIfGreaterThanOrEqual"] = ("<", null),
        ["ThrowIfLessThan"] = (">=", null),
        ["ThrowIfLessThanOrEqual"] = (">", null),
    }.ToImmutableDictionary(StringComparer.Ordinal);

    private static bool IsArgumentGuard(IMethodSymbol method)
        => method.IsStatic &&
           method.Name.StartsWith(GuardPrefix, StringComparison.Ordinal) &&
           GuardClassSet.Contains(AttributeRules.GetFullName(GetGuardClass(method))) &&
           (!method.ContainingType.IsExtension || IsGuardPolyfill(method));

    // The class of a throw helper, or the receiver type of the extension block of a guard polyfill.
    private static INamedTypeSymbol GetGuardClass(IMethodSymbol method)
        => method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol Receiver } ? Receiver : method.ContainingType;

    // A guard polyfill is a static member of an extension block without receiver on an argument exception class, with the name and the number of parameters of a
    // throw helper of .NET, whose last parameter has the type string and the CallerArgumentExpression attribute, and whose other parameters have the type
    // object for ThrowIfNull, string for the string helpers, and a type that the comparison helpers accept, the same for both values.
    private static bool IsGuardPolyfill(IMethodSymbol method)
    {
        if (method is not { IsStatic: true, ContainingType: { IsExtension: true, ExtensionParameter: IParameterSymbol Receiver } } || Receiver.Name.Length > 0 || method.DeclaringSyntaxReferences.IsEmpty)
            return false;

        string ClassName = AttributeRules.GetFullName(GetGuardClass(method));
        ImmutableArray<IParameterSymbol> ParameterList = method.Parameters;

        if (ParameterList.IsEmpty || ParameterList[^1].Type.SpecialType != SpecialType.System_String || !ParameterList[^1].GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == CallerArgumentExpressionName))
            return false;

        if (method.Name == ThrowIfNullName)
            return ClassName == ArgumentNullExceptionName && ParameterList.Length == 2 && ParameterList[0].Type.SpecialType == SpecialType.System_Object;

        if (method.Name is ThrowIfNullOrEmptyName or ThrowIfNullOrWhiteSpaceName)
            return ClassName == ArgumentExceptionName && ParameterList.Length == 2 && ParameterList[0].Type.SpecialType == SpecialType.System_String;

        if (ClassName != ArgumentOutOfRangeExceptionName || !ComparisonGuardTable.TryGetValue(method.Name, out (string Operator, string? Constant) Guard))
            return false;

        bool IsOrdered = Guard.Operator is not ("==" or "!=") || Guard.Constant is not null;

        return Guard.Constant is not null
            ? ParameterList.Length == 2 && IsGuardOperandType(ParameterList[0].Type, IsOrdered)
            : ParameterList.Length == 3 && IsGuardOperandType(ParameterList[0].Type, IsOrdered) && ParameterList[1].Type.Equals(ParameterList[0].Type, SymbolEqualityComparer.Default);
    }

    /// <summary>
    /// Writes <c>assert &lt;&lt;condition&gt;&gt;</c> for a call of a throw helper of an argument exception, without the ending semicolon.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="invocation">The call.</param>
    /// <returns><see langword="true"/> if the assertion is written; <see langword="false"/> if the translation is empty, since the condition always holds.</returns>
    private bool WriteArgumentGuard(BodyContext context, IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod;
        Location CallLocation = invocation.Syntax.GetLocation();
        Counterpart CallCounterpart = Counterpart.Of(invocation.Syntax);
        IOperation X = StripImplicitConversion(GetArgument(invocation, 0));
        ITypeSymbol? XType = X.Type;

        if (Method.Name == ThrowIfNullName && AttributeRules.GetFullName(GetGuardClass(Method)) == ArgumentNullExceptionName)
            return WriteNullGuard(context, X, CallCounterpart, CallLocation);

        if (Method.Name is ThrowIfNullOrEmptyName or ThrowIfNullOrWhiteSpaceName && AttributeRules.GetFullName(GetGuardClass(Method)) == ArgumentExceptionName)
        {
            WriteStringGuard(context, X, Method.Name == ThrowIfNullOrEmptyName, CallCounterpart, CallLocation);
            return true;
        }

        if (!ComparisonGuardTable.TryGetValue(Method.Name, out (string Operator, string? Constant) Guard) ||
            AttributeRules.GetFullName(GetGuardClass(Method)) != ArgumentOutOfRangeExceptionName ||
            XType is null ||
            !IsGuardOperandType(XType, isOrdered: Guard.Operator is not ("==" or "!=") || Guard.Constant is not null))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The throw helper {GetGuardClass(Method).Name}.{Method.Name} is not supported with these arguments.", CallLocation);
        }

        DafnyWriter Left = TranslateValue(context, X);
        DafnyWriter? Right = Guard.Constant is null ? TranslateValue(context, StripImplicitConversion(GetArgument(invocation, 1))) : null;
        DafnyWriter Writer = context.Writer;

        Writer.WriteText("assert (", CallCounterpart);
        Writer.Append(Left);
        Writer.WriteText($" {Guard.Operator} ", CallCounterpart);

        if (Right is null)
            Writer.Write(Guard.Constant ?? string.Empty, CallCounterpart);
        else
            Writer.Append(Right);

        Writer.Write(")", CallCounterpart);
        return true;
    }

    // if (x is null) throw e;, or with x == null, where x is a parameter or a local variable whose type cannot be null: the translation is empty, as for
    // ThrowIfNull, since the condition never holds.
    private bool IsNeverNullGuard(IfStatementSyntax statement)
    {
        if (statement.Else is not null || GetGuardThrow(statement.Statement) is null)
            return false;

        IOperation? Tested = GetOperation<IOperation>(statement.Condition) switch
        {
            IIsPatternOperation { Pattern: IConstantPatternOperation { Value.ConstantValue: { HasValue: true, Value: null } } } IsPattern => IsPattern.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.RightOperand.ConstantValue is { HasValue: true, Value: null } => Binary.LeftOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary when Binary.LeftOperand.ConstantValue is { HasValue: true, Value: null } => Binary.RightOperand,
            _ => null,
        };

        return Tested is not null &&
               StripImplicitConversion(Tested) is IOperation Operand and (IParameterReferenceOperation or ILocalReferenceOperation) &&
               IsNeverNull(GetDeclaredType(Operand));
    }

    private static IOperation GetArgument(IInvocationOperation invocation, int ordinal)
        => invocation.Arguments.First(p => p.Parameter?.Ordinal == ordinal).Value;

    private static IOperation StripImplicitConversion(IOperation operation)
        => operation is IConversionOperation { IsImplicit: true } Conversion ? StripImplicitConversion(Conversion.Operand) : operation;

    // Integer types and char for the comparisons with zero and the ordered comparisons, and the types with a direct == for ThrowIfEqual and ThrowIfNotEqual.
    private static bool IsGuardOperandType(ITypeSymbol type, bool isOrdered)
        => IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || (!isOrdered && type is INamedTypeSymbol Named && IsSimpleEquality(Named));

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

        DafnyWriter Value = TranslateValue(context, x);
        DafnyWriter Writer = context.Writer;
        string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(Function)), Function.Name, location);

        Writer.WriteText("assert ", counterpart);

        if (isNullOrEmpty)
        {
            Writer.Write("(", counterpart);
            WriteStringFunction(Writer, StringType, InequalityOperatorName, p => p.Append(Value), p => p.Write("null", counterpart), counterpart, location, x.Syntax.ToString());
            Writer.WriteText(" && (", counterpart);
            Writer.Append(Value);
            Writer.WriteText($".{Name}() > 0))", counterpart);
        }
        else
        {
            Writer.Write("!", counterpart);
            WriteStaticPrefix(Writer, StringType, counterpart, location);
            Writer.Write(Name, counterpart);
            Writer.Write("(", counterpart);
            Writer.Append(Value);
            Writer.Write(")", counterpart);
        }
    }

    // assert x != null;, or assert x.HasValue?; for a nullable value type. The translation is empty if x cannot be null. A closure type is a trait, as a class,
    // and a Func value is a function value, which is never null.
    private bool WriteNullGuard(BodyContext context, IOperation x, Counterpart counterpart, Location location)
    {
        ITypeSymbol? Type = x.Type;

        // mpq_t and mpz_t are Nullable values if their declared type can be null, and are never null otherwise.
        if (IsExternalValueType(Type) && !CanBeNull(GetDeclaredType(x)))
            return false;

        bool IsNullableValue = Type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || IsExternalValueType(Type);

        if (Type is null || !(IsNullableValue || IsClosureType(Type) || IsFuncType(Type) || Type.TypeKind is TypeKind.Class or TypeKind.Interface or TypeKind.Array))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArgumentGuard, $"The argument {x.Syntax} of ThrowIfNull has a type that is not supported.", location);

        if (IsFuncType(Type) || (!IsNullableValue && !CanBeNull(Type)))
            return false;

        DafnyWriter Value = TranslateValue(context, x);
        DafnyWriter Writer = context.Writer;

        Writer.WriteText("assert ", counterpart);

        if (IsNullableValue)
        {
            Writer.Append(Value);
            Writer.WriteText(".HasValue?", counterpart);
        }
        else if (Type.SpecialType == SpecialType.System_String)
        {
            WriteStringFunction(Writer, (INamedTypeSymbol)Type, InequalityOperatorName, p => p.Append(Value), p => p.Write("null", counterpart), counterpart, location, x.Syntax.ToString());
        }
        else
        {
            Writer.Write("(", counterpart);
            Writer.Append(Value);
            Writer.WriteText(" != null)", counterpart);
        }

        return true;
    }
}
