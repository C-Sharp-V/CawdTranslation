namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <c>mpq_t</c> and <c>mpz_t</c>, the exact rational and integer types of MpfrDotNet, to the newtypes <c>rational</c> and <c>integer</c> of the
/// framework, and their nullable forms to <c>Nullable&lt;rational&gt;</c> and <c>Nullable&lt;integer&gt;</c> (see the Exact Rationals section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string MpfrDotNetName = "MpfrDotNet";
    private const string RationalTypeId = "T:MpirDotNet.mpq_t";
    private const string DisposeName = "Dispose";
    private const string NullableName = "Nullable";

    // The alternatives suggested for the members of mpq_t and mpz_t that the framework doesn't declare, by name.
    private static readonly ImmutableDictionary<string, string> ExternalValueAlternativeTable = new Dictionary<string, string>
    {
        ["op_Division"] = "use Quotient(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since / truncates toward zero",
        ["op_Modulus"] = "use Remainder(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since % truncates toward zero",
        ["op_LeftShift"] = "multiply by a power of two",
        ["op_RightShift"] = "divide by a power of two",
        ["ToString"] = "the translation doesn't model the text of a value",
        ["Clone"] = "use the copy constructor",
        ["SetNumerator"] = "create a new instance, since an instance is modeled by its value",
        ["SetDenominator"] = "create a new instance, since an instance is modeled by its value",
        ["Canonicalize"] = "every value is already canonical",
        ["Swap"] = "swap the variables",
        ["Equals"] = "use Equals with an argument of the same type, or ==",
        ["CompareTo"] = "use CompareTo with an argument of a numeric type, mpq_t or mpz_t",
    }.ToImmutableDictionary();

    /// <summary>
    /// Gets whether a type is <c>mpq_t</c> or <c>mpz_t</c> of MpfrDotNet, recognized by its documentation comment ID and the name of its assembly.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is <c>mpq_t</c> or <c>mpz_t</c>, nullable or not; otherwise, <see langword="false"/>.</returns>
    public static bool IsExternalValueType([NotNullWhen(true)] ITypeSymbol? type)
        => type is INamedTypeSymbol { ContainingAssembly.Name: MpfrDotNetName } Named && ExternalValueTypeNameTable.ContainsKey(Identifiers.GetTypeId(Named));

    // rational or integer, once the version of the assembly of the type is checked.
    private string GetExternalValueTypeName(INamedTypeSymbol type, Location location)
    {
        CheckExternalAssemblyVersion(type.ContainingAssembly, location);
        return ExternalValueTypeNameTable[Identifiers.GetTypeId(type)];
    }

    // The declarations of the framework are valid only for the versions of an external assembly that the manifest lists.
    private void CheckExternalAssemblyVersion(IAssemblySymbol assembly, Location location)
    {
        Version ReferencedVersion = assembly.Identity.Version;

        if (!framework.TryGetExternalAssemblyVersions(assembly.Name, out ImmutableArray<Version> VersionList))
            throw UnsupportedException.Create(UnsupportedCode.ExternalAssemblyVersion, $"The assembly {assembly.Name} is not an external assembly of the CAWD framework.", location);

        if (!VersionList.Contains(ReferencedVersion))
        {
            string ListedVersions = string.Join(", ", VersionList.Select(p => p.ToString()));

            throw UnsupportedException.Create(UnsupportedCode.ExternalAssemblyVersion, $"Version {ReferencedVersion} of the assembly {assembly.Name} is referenced, but the CAWD framework declares its types for version {ListedVersions} only.", location);
        }
    }

    // rational or integer, or Nullable<rational> or Nullable<integer> for a type that can be null.
    private void WriteExternalValueType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        string Name = GetExternalValueTypeName(type, location);

        if (CanBeNull(type))
        {
            writer.Write(NullableName, counterpart);
            writer.Write("<", counterpart);
            writer.Write(Name, counterpart);
            writer.Write(">", counterpart);
        }
        else
        {
            writer.Write(Name, counterpart);
        }
    }

    // rational. or integer., the newtype that declares the static members of the type.
    private bool TryWriteExternalValueStaticPrefix(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (!IsExternalValueType(type))
            return false;

        writer.Write(GetExternalValueTypeName(type, location), counterpart);
        writer.Write(".", counterpart);
        return true;
    }

    // C# has no conversion between mpq_t and mpq_t?, but their Dafny types differ: a value is converted to the form where it is stored, passed or dereferenced,
    // HasValue(<<value>>) where null is allowed, and <<value>>.Value elsewhere, whose precondition Dafny proves, where C# would throw NullReferenceException.
    private bool TryWriteExternalValueForm(DafnyWriter writer, IOperation operation)
    {
        if (!IsExternalValueType(operation.Type) || GetExpectedExternalNullability(operation) is not bool IsNullableExpected || IsNullableExternalValue(operation) == IsNullableExpected)
            return false;

        Counterpart ValueCounterpart = Counterpart.Of(operation.Syntax);

        if (IsNullableExpected)
        {
            writer.WriteText("HasValue(", ValueCounterpart);
            WriteOperationValue(writer, operation);
            writer.Write(")", ValueCounterpart);
        }
        else
        {
            WriteOperationValue(writer, operation);
            writer.WriteText(".Value", ValueCounterpart);
        }

        return true;
    }

    // Whether the place of a value of mpq_t or mpz_t allows null: true for a variable, a parameter, a field, a property or a return value that can be null, false
    // for one that cannot and for the receiver of a member, or null if the place doesn't constrain the form of the value.
    private static bool? GetExpectedExternalNullability(IOperation operation)
        => operation.Parent switch
        {
            IInvocationOperation Invocation when Invocation.Instance == operation => false,
            IPropertyReferenceOperation Property when Property.Instance == operation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } Binary => CanBeNull(Method.Parameters[Binary.LeftOperand == operation ? 0 : 1].Type),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => CanBeNull(Method.Parameters[0].Type),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => CanBeNull(Method.Parameters[0].Type),
            ICompoundAssignmentOperation { OperatorMethod: IMethodSymbol Method } Compound when Compound.Value == operation => CanBeNull(Method.Parameters[1].Type),
            IConditionalOperation Conditional when Conditional.Condition != operation => IsNullableExternalValue(Conditional),
            _ => GetTargetType(operation) is ITypeSymbol Target && IsExternalValueType(Target) ? CanBeNull(Target) : null,
        };

    // Whether the translation of a value of mpq_t or mpz_t is a Nullable value: from the declared type of what it reads, since the type of the operation follows
    // the null state that C# computes.
    private static bool IsNullableExternalValue(IOperation operation)
        => operation switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IParameterReferenceOperation Parameter => CanBeNull(Parameter.Parameter.Type),
            ILocalReferenceOperation Local => CanBeNull(Local.Local.Type),
            IFieldReferenceOperation Field => CanBeNull(Field.Field.Type),
            IPropertyReferenceOperation Property => CanBeNull(Property.Property.Type),
            IInvocationOperation Invocation => CanBeNull(Invocation.TargetMethod.ReturnType),
            IObjectCreationOperation or IThrowOperation or IConditionalAccessInstanceOperation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } => CanBeNull(Method.ReturnType),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => CanBeNull(Method.ReturnType),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => CanBeNull(Method.ReturnType),
            IConversionOperation Conversion => IsNullableExternalValue(Conversion.Operand),
            ICoalesceOperation Coalesce => IsNullableExternalValue(Coalesce.WhenNull),
            IConditionalOperation { WhenFalse: IOperation WhenFalse } Conditional => IsNullableExternalValue(Conditional.WhenTrue) || IsNullableExternalValue(WhenFalse),
            IArrayElementReferenceOperation { ArrayReference.Type: IArrayTypeSymbol Array } => CanBeNull(Array.ElementType),
            IDefaultValueOperation => true,
            _ => operation.Type is null || CanBeNull(operation.Type),
        };

    // x ?? y on mpq_t or mpz_t: (if <<x>>.HasValue? then <<x>>.Value else <<y>>), or <<x>> if x cannot be null.
    private bool TryWriteExternalValueCoalesce(DafnyWriter writer, ICoalesceOperation coalesce, ITypeSymbol leftType, Counterpart counterpart)
    {
        if (!IsExternalValueType(leftType))
            return false;

        if (IsNullableExternalValue(coalesce.Value))
            WriteNullableCoalesce(writer, coalesce, counterpart);
        else
            WriteValue(writer, coalesce.Value);

        return true;
    }

    // A creation of mpq_t or mpz_t from a string, translated to the constant value of the text.
    private static bool IsExternalValueStringCreation(IObjectCreationOperation creation)
        => IsExternalValueType(creation.Type) && creation.Constructor is IMethodSymbol { Parameters: [{ Type.SpecialType: SpecialType.System_String }, ..] };

    // A creation of mpq_t or mpz_t: the constant of a constructor from a string, or a call of the static function of the constructor, unless the constructor is
    // not declared.
    private bool TryWriteExternalValueCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor)
    {
        if (!IsExternalValueType(type))
            return false;

        Location CreationLocation = creation.Syntax.GetLocation();

        if (IsExternalValueStringCreation(creation))
        {
            string Name = GetExternalValueTypeName(type, CreationLocation);
            bool IsRational = Identifiers.GetTypeId(type) == RationalTypeId;

            ParseExternalValueText(creation, IsRational, out BigInteger Numerator, out BigInteger Denominator);
            writer.WriteText(FormatExactConstant(Name, IsRational, Numerator, Denominator), Counterpart.Of(creation.Syntax));
            return true;
        }

        CheckExternalValueConstructor(constructor, CreationLocation);
        return false;
    }

    private void CheckExternalValueConstructor(IMethodSymbol constructor, Location location)
    {
        if (!framework.IsDeclaredMethod(constructor.OriginalDefinition))
            throw CreateExternalValueMemberException(constructor, location);
    }

    // The value of a constructor from a string: the text and the base must be constants.
    private static void ParseExternalValueText(IObjectCreationOperation creation, bool isRational, out BigInteger numerator, out BigInteger denominator)
    {
        Location CreationLocation = creation.Syntax.GetLocation();
        IOperation Text = creation.Arguments.First(p => p.Parameter?.Ordinal == 0).Value;
        IOperation? Base = creation.Arguments.FirstOrDefault(p => p.Parameter is { Ordinal: 1, Type.SpecialType: not SpecialType.System_Boolean })?.Value;
        string TypeName = isRational ? "mpq_t" : "mpz_t";

        if (Text.ConstantValue is not { HasValue: true, Value: string TextValue })
            throw UnsupportedException.Create(UnsupportedCode.RationalMember, $"The text {Text.Syntax} of the {TypeName} constructor is not a constant string: only constant strings are parsed by the translation.", CreationLocation);

        int BaseValue = Base is null ? ExactRationalText.DefaultBase :
                        Base.ConstantValue is { HasValue: true, Value: int or uint } Constant ? Convert.ToInt32(Constant.Value, CultureInfo.InvariantCulture) :
                        throw UnsupportedException.Create(UnsupportedCode.RationalMember, $"The base {Base.Syntax} of the {TypeName} constructor is not a constant.", CreationLocation);

        if (!ExactRationalText.TryParse(TextValue, BaseValue, isRational, out numerator, out denominator, out string Reason))
            throw UnsupportedException.Create(UnsupportedCode.RationalMember, $"The text \"{TextValue}\" of the {TypeName} constructor in base {BaseValue} is not supported: {Reason}.", CreationLocation);
    }

    // (<<n>> as integer), (<<n>>.0 as rational), or ((<<n>>.0 / <<d>>.0) as rational) for a canonical fraction whose denominator is not 1.
    private static string FormatExactConstant(string typeName, bool isRational, BigInteger numerator, BigInteger denominator)
    {
        string Numerator = numerator.ToString(CultureInfo.InvariantCulture);

        return !isRational ? $"({Numerator} as {typeName})" :
               denominator.IsOne ? $"({Numerator}.0 as {typeName})" :
               $"(({Numerator}.0 / {denominator.ToString(CultureInfo.InvariantCulture)}.0) as {typeName})";
    }

    // A member of mpq_t or mpz_t that the framework doesn't declare, such as the members that modify an instance.
    private static UnsupportedException CreateExternalValueMemberException(IMethodSymbol method, Location location)
    {
        string Detail = ExternalValueAlternativeTable.TryGetValue(method.Name, out string? Alternative)
            ? $"The member {method.ToDisplayString()} is not supported: {Alternative}."
            : $"The member {method.ToDisplayString()} is not supported: the CAWD framework doesn't declare it.";

        return UnsupportedException.Create(UnsupportedCode.RationalMember, Detail, location, method);
    }

    // A method, an operator, a conversion or an accessor of mpq_t or mpz_t.
    private static bool IsExternalValueMember(IMethodSymbol method)
        => IsExternalValueType(method.ContainingType);

    // Dispose() on mpq_t or mpz_t has no effect: an instance is modeled by its value, which remains available.
    private static bool IsExternalValueDispose(IInvocationOperation invocation)
        => invocation.TargetMethod is { Name: DisposeName, Parameters.IsEmpty: true } && IsExternalValueType(invocation.TargetMethod.ContainingType);

    // Only a receiver that contains a hoisted part, such as a call that can have an effect, is evaluated.
    private void WriteExternalValueDispose(BodyContext context, IInvocationOperation invocation, Counterpart semicolon)
    {
        if (invocation.Instance is not IOperation Instance || !NeedsHoisting(Instance))
            return;

        DafnyWriter Value = TranslateValue(context, Instance, isDirect: true);

        context.Writer.WriteText("var _ := ", Counterpart.Of(invocation.Syntax));
        context.Writer.Append(Value);
        EndStatement(context.Writer, semicolon);
    }

    // <<target>> := <<#type>>.<<#operator>>(<<target>>, <<value>>);, for a compound assignment or an increment with an operator of mpq_t or mpz_t, with the
    // target read as a value, and the result converted back to the form of the target.
    private void WriteExternalValueAssignment(BodyContext context, IOperation operation, IMethodSymbol method, IOperation? value, Counterpart semicolon)
    {
        IOperation Target = operation is ICompoundAssignmentOperation Compound ? Compound.Target : ((IIncrementOrDecrementOperation)operation).Target;
        Counterpart OperatorCounterpart = GetOperatorCounterpart(operation);
        DafnyWriter? Variable = TranslateTarget(context, Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(Target.Syntax), operation.Syntax.GetLocation());
        DafnyWriter? Value = value is null ? null : TranslateValue(context, value);
        bool IsNullableTarget = CanBeNull(Property?.Type ?? GetDeclaredType(Target));
        bool IsWrapped = IsNullableTarget && !CanBeNull(method.ReturnType);
        DafnyWriter NewValue = new();

        void Operand(DafnyWriter p)
        {
            p.Append(Read);

            if (IsNullableTarget && !CanBeNull(method.Parameters[0].Type))
                p.WriteText(".Value", OperatorCounterpart);
        }

        Action<DafnyWriter>[] OperandList = Value is null ? [Operand] : [Operand, p => p.Append(Value)];

        if (IsWrapped)
            NewValue.WriteText("HasValue(", OperatorCounterpart);

        WriteOperatorFunction(NewValue, operation, method, OperandList, OperatorCounterpart);

        if (IsWrapped)
            NewValue.Write(")", OperatorCounterpart);

        WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    // A static readonly field of mpq_t or mpz_t whose initializer is a constant value of the model, such as new(1, 100UL), and that no static constructor can
    // assign, is a const field with that value, so that the conditions that read it know it.
    private bool IsExternalValueConstantField(INamedTypeSymbol type, InstanceField field)
        => field is { IsReadOnly: true, Member: IFieldSymbol { IsStatic: true } } &&
           IsExternalValueType(field.Type) &&
           field.Initializer is EqualsValueClauseSyntax Initializer &&
           type.StaticConstructors.All(p => p.IsImplicitlyDeclared) &&
           GetSemanticModel(Initializer.SyntaxTree).GetOperation(Initializer.Value) is IOperation Value &&
           IsExternalValueConstantExpression(GetConvertedOperation(Value));

    // Constants, and the creations, operators, conversions and calls of framework functions that read no mutable state, applied to constants.
    private bool IsExternalValueConstantExpression(IOperation operation)
    {
        bool IsSupported = operation switch
        {
            { ConstantValue.HasValue: true } => true,
            IObjectCreationOperation Creation => IsExternalValueStringCreation(Creation) || (Creation.Constructor is IMethodSymbol Constructor && IsStateFreeFrameworkFunction(Constructor)),
            IInvocationOperation Invocation => Invocation.Instance is null && IsStateFreeFrameworkFunction(Invocation.TargetMethod),
            IPropertyReferenceOperation { Instance: null, Property.GetMethod: IMethodSymbol Getter } => IsStateFreeFrameworkFunction(Getter),
            IBinaryOperation Binary => Binary.OperatorMethod is IMethodSymbol Method && IsStateFreeOperatorMethod(Method),
            IUnaryOperation Unary => Unary.OperatorMethod is IMethodSymbol Method && IsStateFreeOperatorMethod(Method),
            IConversionOperation Conversion => IsStateFreeOperatorMethod(Conversion.OperatorMethod),
            IArgumentOperation => true,
            _ => false,
        };

        return IsSupported && (operation.ConstantValue.HasValue || operation.ChildOperations.All(IsExternalValueConstantExpression));
    }

    // A pure method of the compilation could read a static field whose initializer has not run yet, so only the framework functions are constants.
    private bool IsStateFreeFrameworkFunction(IMethodSymbol method)
        => IsFrameworkFunction(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState;

    // const <<#name>>: <<type>> := <<initializer>>, for a static readonly field whose value is a constant of the model.
    private void WriteExternalValueConstantInitializer(DafnyWriter writer, InstanceField field)
    {
        if (field.Initializer is not EqualsValueClauseSyntax Initializer)
            throw new InvalidOperationException($"The field {field.Member.Name} has no initializer.");

        Counterpart InitializerCounterpart = Counterpart.Of(Initializer);
        DafnyWriter Value = TranslateExpression(Initializer.Value);

        writer.WriteText(" := ", InitializerCounterpart);
        writer.Append(Value);
    }
}
