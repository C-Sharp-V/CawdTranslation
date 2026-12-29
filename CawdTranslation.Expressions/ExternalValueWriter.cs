namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the creations and the constants of the exact rational and integer types (see the Exact Rationals section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="types">Writes the types.</param>
internal sealed class ExternalValueWriter(FrameworkDescription framework, TypeWriter types)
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
}
