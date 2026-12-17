namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Immutable;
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
    private const string RationalTypeId = "T:MpirDotNet.mpq_t";
    private const string NullableName = "Nullable";

    // rational or integer, once the version of the assembly of the type is checked.
    private string GetExternalValueTypeName(INamedTypeSymbol type, Location location)
    {
        CheckExternalAssemblyVersion(type.ContainingAssembly, location);
        return TypeRules.ExternalValueTypeNameTable[Identifiers.GetTypeId(type)];
    }

    // The declarations of the framework are valid only for the versions of an external assembly that the manifest lists.
    private void CheckExternalAssemblyVersion(IAssemblySymbol assembly, Location location)
    {
        Version ReferencedVersion = assembly.Identity.Version;

        if (!Framework.TryGetExternalAssemblyVersions(assembly.Name, out ImmutableArray<Version> VersionList))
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

        if (TypeRules.CanBeNull(type))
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
        if (!TypeRules.IsExternalValueType(type))
            return false;

        writer.Write(GetExternalValueTypeName(type, location), counterpart);
        writer.Write(".", counterpart);
        return true;
    }

    // C# has no conversion between mpq_t and mpq_t?, but their Dafny types differ: a value is converted to the form where it is stored, passed or dereferenced,
    // HasValue(<<value>>) where null is allowed, and <<value>>.Value elsewhere, whose precondition Dafny proves, where C# would throw NullReferenceException.
    private bool TryWriteExternalValueForm(DafnyWriter writer, IOperation operation)
    {
        if (!TypeRules.IsExternalValueType(operation.Type) || GetExpectedExternalNullability(operation) is not bool IsNullableExpected || IsNullableExternalValue(operation) == IsNullableExpected)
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
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } Binary => TypeRules.CanBeNull(Method.Parameters[Binary.LeftOperand == operation ? 0 : 1].Type),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            ICompoundAssignmentOperation { OperatorMethod: IMethodSymbol Method } Compound when Compound.Value == operation => TypeRules.CanBeNull(Method.Parameters[1].Type),
            IConditionalOperation Conditional when Conditional.Condition != operation => IsNullableExternalValue(Conditional),
            _ => OperationRules.GetTargetType(operation) is ITypeSymbol Target && TypeRules.IsExternalValueType(Target) ? TypeRules.CanBeNull(Target) : null,
        };

    // Whether the translation of a value of mpq_t or mpz_t is a Nullable value: from the declared type of what it reads, since the type of the operation follows
    // the null state that C# computes.
    private static bool IsNullableExternalValue(IOperation operation)
        => operation switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IParameterReferenceOperation Parameter => TypeRules.CanBeNull(Parameter.Parameter.Type),
            ILocalReferenceOperation Local => TypeRules.CanBeNull(Local.Local.Type),
            IFieldReferenceOperation Field => TypeRules.CanBeNull(Field.Field.Type),
            IPropertyReferenceOperation Property => TypeRules.CanBeNull(Property.Property.Type),
            IInvocationOperation Invocation => TypeRules.CanBeNull(Invocation.TargetMethod.ReturnType),
            IObjectCreationOperation or IThrowOperation or IConditionalAccessInstanceOperation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IConversionOperation Conversion => IsNullableExternalValue(Conversion.Operand),
            ICoalesceOperation Coalesce => IsNullableExternalValue(Coalesce.WhenNull),
            IConditionalOperation { WhenFalse: IOperation WhenFalse } Conditional => IsNullableExternalValue(Conditional.WhenTrue) || IsNullableExternalValue(WhenFalse),
            IArrayElementReferenceOperation { ArrayReference.Type: IArrayTypeSymbol Array } => TypeRules.CanBeNull(Array.ElementType),
            IDefaultValueOperation => true,
            _ => operation.Type is null || TypeRules.CanBeNull(operation.Type),
        };

    // x ?? y on mpq_t or mpz_t: (if <<x>>.HasValue? then <<x>>.Value else <<y>>), or <<x>> if x cannot be null.
    private bool TryWriteExternalValueCoalesce(DafnyWriter writer, ICoalesceOperation coalesce, ITypeSymbol leftType, Counterpart counterpart)
    {
        if (!TypeRules.IsExternalValueType(leftType))
            return false;

        if (IsNullableExternalValue(coalesce.Value))
            WriteNullableCoalesce(writer, coalesce, counterpart);
        else
            WriteValue(writer, coalesce.Value);

        return true;
    }

    // A creation of mpq_t or mpz_t: the constant of a constructor from a string, or a call of the static function of the constructor, unless the constructor is
    // not declared.
    private bool TryWriteExternalValueCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor)
    {
        if (!TypeRules.IsExternalValueType(type))
            return false;

        Location CreationLocation = creation.Syntax.GetLocation();

        if (MemberRules.IsExternalValueStringCreation(creation))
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
        if (!Framework.IsDeclaredMethod(constructor.OriginalDefinition))
            throw MemberRules.CreateExternalValueMemberException(constructor, location);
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

    // Only a receiver that contains a hoisted part, such as a call that can have an effect, is evaluated.
    private void WriteExternalValueDispose(BodyContext context, IInvocationOperation invocation, Counterpart semicolon)
    {
        if (invocation.Instance is not IOperation Instance || !Analysis.NeedsHoisting(Instance))
            return;

        DafnyWriter Value = TranslateValue(context, Instance, isDirect: true);

        context.Writer.WriteText("var _ := ", Counterpart.Of(invocation.Syntax));
        context.Writer.Append(Value);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    // <<target>> := <<#type>>.<<#operator>>(<<target>>, <<value>>);, for a compound assignment or an increment with an operator of mpq_t or mpz_t, with the
    // target read as a value, and the result converted back to the form of the target.
    private void WriteExternalValueAssignment(BodyContext context, IOperation operation, IMethodSymbol method, IOperation? value, Counterpart semicolon)
    {
        IOperation Target = operation is ICompoundAssignmentOperation Compound ? Compound.Target : ((IIncrementOrDecrementOperation)operation).Target;
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(operation);
        DafnyWriter? Variable = TranslateTarget(context, Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(Target.Syntax), operation.Syntax.GetLocation());
        DafnyWriter? Value = value is null ? null : TranslateValue(context, value);
        bool IsNullableTarget = TypeRules.CanBeNull(Property?.Type ?? OperationRules.GetDeclaredType(Target));
        bool IsWrapped = IsNullableTarget && !TypeRules.CanBeNull(method.ReturnType);
        DafnyWriter NewValue = new();

        void Operand(DafnyWriter p)
        {
            p.Append(Read);

            if (IsNullableTarget && !TypeRules.CanBeNull(method.Parameters[0].Type))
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
           TypeRules.IsExternalValueType(field.Type) &&
           field.Initializer is EqualsValueClauseSyntax Initializer &&
           type.StaticConstructors.All(p => p.IsImplicitlyDeclared) &&
           Sources.GetSemanticModel(Initializer.SyntaxTree).GetOperation(Initializer.Value) is IOperation Value &&
           IsExternalValueConstantExpression(OperationRules.GetConvertedOperation(Value));

    // Constants, and the creations, operators, conversions and calls of framework functions that read no mutable state, applied to constants.
    private bool IsExternalValueConstantExpression(IOperation operation)
    {
        bool IsSupported = operation switch
        {
            { ConstantValue.HasValue: true } => true,
            IObjectCreationOperation Creation => MemberRules.IsExternalValueStringCreation(Creation) || (Creation.Constructor is IMethodSymbol Constructor && IsStateFreeFrameworkFunction(Constructor)),
            IInvocationOperation Invocation => Invocation.Instance is null && IsStateFreeFrameworkFunction(Invocation.TargetMethod),
            IPropertyReferenceOperation { Instance: null, Property.GetMethod: IMethodSymbol Getter } => IsStateFreeFrameworkFunction(Getter),
            IBinaryOperation Binary => Binary.OperatorMethod is IMethodSymbol Method && Analysis.IsStateFreeOperatorMethod(Method),
            IUnaryOperation Unary => Unary.OperatorMethod is IMethodSymbol Method && Analysis.IsStateFreeOperatorMethod(Method),
            IConversionOperation Conversion => Analysis.IsStateFreeOperatorMethod(Conversion.OperatorMethod),
            IArgumentOperation => true,
            _ => false,
        };

        return IsSupported && (operation.ConstantValue.HasValue || operation.ChildOperations.All(IsExternalValueConstantExpression));
    }

    // A pure method of the compilation could read a static field whose initializer has not run yet, so only the framework functions are constants.
    private bool IsStateFreeFrameworkFunction(IMethodSymbol method)
        => Members.IsFrameworkFunction(method) && Framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState;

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
