namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the creations and the constants of the exact rational and integer types (see the Exact Rationals section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
internal sealed class ExternalValueWriter(FrameworkDescription framework, SourceCompilations sources, MemberResolver members, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister)
{
    private const string RationalTypeId = "T:MpirDotNet.mpq_t";

    /// <summary>
    /// Writes a creation of <c>mpq_t</c> or <c>mpz_t</c>: the constant of a constructor from a string, or a call of the static function of the constructor.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <param name="type">The created type.</param>
    /// <param name="constructor">The constructor.</param>
    /// <returns><see langword="true"/> if the type is one of these types; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The constructor is not declared, or its text is not a constant.</exception>
    /// <remarks>
    /// A creation of mpq_t or mpz_t: the constant of a constructor from a string, or a call of the static function of the constructor, unless the constructor is
    /// not declared.
    /// </remarks>
    public bool TryWriteExternalValueCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor)
    {
        if (!TypeRules.IsExternalValueType(type))
            return false;

        Location CreationLocation = creation.Syntax.GetLocation();

        if (MemberRules.IsExternalValueStringCreation(creation))
        {
            string Name = types.GetExternalValueTypeName(type, CreationLocation);
            bool IsRational = Identifiers.GetTypeId(type) == RationalTypeId;

            ParseExternalValueText(creation, IsRational, out BigInteger Numerator, out BigInteger Denominator);
            writer.WriteText(FormatExactConstant(Name, IsRational, Numerator, Denominator), Counterpart.Of(creation.Syntax));
            return true;
        }

        CheckExternalValueConstructor(constructor, CreationLocation);
        return false;
    }

    /// <summary>
    /// Gets whether a static readonly field of <c>mpq_t</c> or <c>mpz_t</c> has an initializer that is a constant value of the model, and is assigned by no static constructor.
    /// </summary>
    /// <param name="type">The type that declares the field.</param>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> if the field is such a constant; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A static readonly field of mpq_t or mpz_t whose initializer is a constant value of the model, such as new(1, 100UL), and that no static constructor can
    /// assign, is a const field with that value, so that the conditions that read it know it.
    /// </remarks>
    public bool IsExternalValueConstantField(INamedTypeSymbol type, InstanceField field)
        => field is { IsReadOnly: true, Member: IFieldSymbol { IsStatic: true } } &&
           TypeRules.IsExternalValueType(field.Type) &&
           field.Initializer is EqualsValueClauseSyntax Initializer &&
           type.StaticConstructors.All(p => p.IsImplicitlyDeclared) &&
           sources.GetSemanticModel(Initializer.SyntaxTree).GetOperation(Initializer.Value) is IOperation Value &&
           IsExternalValueConstantExpression(OperationRules.GetConvertedOperation(Value));

    /// <summary>
    /// Writes the type and the initializer of a static readonly field whose value is a constant of the model.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The field.</param>
    /// <remarks>
    /// const &lt;&lt;#name&gt;&gt;: &lt;&lt;type&gt;&gt; := &lt;&lt;initializer&gt;&gt;, for a static readonly field whose value is a constant of the model.
    /// </remarks>
    public void WriteExternalValueConstantInitializer(DafnyWriter writer, InstanceField field)
    {
        if (field.Initializer is not EqualsValueClauseSyntax Initializer)
            throw new InvalidOperationException($"The field {field.Member.Name} has no initializer.");

        Counterpart InitializerCounterpart = Counterpart.Of(Initializer);
        DafnyWriter Value = hoister.TranslateExpression(Initializer.Value);

        writer.WriteText(" := ", InitializerCounterpart);
        writer.Append(Value);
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

    private void CheckExternalValueConstructor(IMethodSymbol constructor, Location location)
    {
        if (!framework.IsDeclaredMethod(constructor.OriginalDefinition))
            throw MemberRules.CreateExternalValueMemberException(constructor, location);
    }

    // Constants, and the creations, operators, conversions and calls of framework functions that read no mutable state, applied to constants.
    private bool IsExternalValueConstantExpression(IOperation operation)
    {
        bool IsSupported = operation switch
        {
            { ConstantValue.HasValue: true } => true,
            IObjectCreationOperation Creation => MemberRules.IsExternalValueStringCreation(Creation) || (Creation.Constructor is IMethodSymbol Constructor && IsStateFreeFrameworkFunction(Constructor)),
            IInvocationOperation Invocation => Invocation.Instance is null && IsStateFreeFrameworkFunction(Invocation.TargetMethod),
            IPropertyReferenceOperation { Instance: null, Property.GetMethod: IMethodSymbol Getter } => IsStateFreeFrameworkFunction(Getter),
            IBinaryOperation Binary => Binary.OperatorMethod is IMethodSymbol Method && analysis.IsStateFreeOperatorMethod(Method),
            IUnaryOperation Unary => Unary.OperatorMethod is IMethodSymbol Method && analysis.IsStateFreeOperatorMethod(Method),
            IConversionOperation Conversion => analysis.IsStateFreeOperatorMethod(Conversion.OperatorMethod),
            IArgumentOperation => true,
            _ => false,
        };

        return IsSupported && (operation.ConstantValue.HasValue || operation.ChildOperations.All(IsExternalValueConstantExpression));
    }

    // A pure method of the compilation could read a static field whose initializer has not run yet, so only the framework functions are constants.
    private bool IsStateFreeFrameworkFunction(IMethodSymbol method)
        => members.IsFrameworkFunction(method) && framework.IsFunction(method.OriginalDefinition, out bool ReadsNoState) && ReadsNoState;
}
