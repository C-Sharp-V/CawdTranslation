namespace CSharpV.Cawd.Translation.Core;

using System.Numerics;

/// <summary>
/// Parses the constant strings of the constructors of <c>mpq_t</c> and <c>mpz_t</c>, with a subset of the rules of <c>mpq_set_str</c> and <c>mpz_set_str</c>
/// of GMP and MPIR, on which both libraries agree (see the Exact Rationals section of the specification).
/// </summary>
internal static class ExactRationalText
{
    /// <summary>
    /// The base of the constructors without a base argument.
    /// </summary>
    public const int DefaultBase = 10;

    private const int MaxBase = 36;
    private const int LetterValue = 10;

    /// <summary>
    /// Parses a text: an optional <c>-</c>, followed by the digits of the base, and for a rational an optional <c>/</c> followed by the digits of a nonzero
    /// denominator. With base 0, each number gives its base with a prefix: <c>0x</c> or <c>0X</c> for 16, <c>0</c> for 8, and none for 10. The value of a
    /// rational is canonicalized.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="numberBase">The base: 0, or from 2 to 36.</param>
    /// <param name="isRational">Whether the text can have a denominator.</param>
    /// <param name="numerator">The numerator of the canonical value, if the text is supported.</param>
    /// <param name="denominator">The denominator of the canonical value, positive, and 1 for an integer.</param>
    /// <param name="reason">Why the text is not supported, if it is not.</param>
    /// <returns><see langword="true"/> if the text is supported; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(string text, int numberBase, bool isRational, out BigInteger numerator, out BigInteger denominator, out string reason)
    {
        numerator = BigInteger.Zero;
        denominator = BigInteger.One;

        if (numberBase is not 0 and (< 2 or > MaxBase))
        {
            reason = "only the bases 0 and 2 to 36 are supported";
            return false;
        }

        string[] PartList = isRational ? text.Split('/') : [text];
        string NumeratorText = PartList[0];
        bool IsNegative = NumeratorText.Length > 0 && NumeratorText[0] == '-';

        if (PartList.Length > 2)
        {
            reason = "the text has more than one /";
            return false;
        }

        if (!TryParseNatural(IsNegative ? NumeratorText[1..] : NumeratorText, numberBase, out BigInteger Magnitude, out reason))
            return false;

        if (PartList.Length == 2 && !TryParseDenominator(PartList[1], numberBase, out denominator, out reason))
            return false;

        numerator = IsNegative ? -Magnitude : Magnitude;

        BigInteger Divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);

        numerator /= Divisor;
        denominator /= Divisor;
        return true;
    }

    private static bool TryParseDenominator(string text, int numberBase, out BigInteger denominator, out string reason)
    {
        if (!TryParseNatural(text, numberBase, out denominator, out reason))
            return false;

        if (denominator.IsZero)
            reason = "the denominator is zero";

        return !denominator.IsZero;
    }

    // Digits of the base, with the prefix of the base if it is 0.
    private static bool TryParseNatural(string text, int numberBase, out BigInteger value, out string reason)
    {
        value = BigInteger.Zero;
        int Start = 0;
        int Base = numberBase;

        if (Base == 0)
        {
            Base = DefaultBase;

            if (text.StartsWith("0x", System.StringComparison.OrdinalIgnoreCase))
            {
                Base = 16;
                Start = 2;
            }
            else if (text.StartsWith("0b", System.StringComparison.OrdinalIgnoreCase))
            {
                reason = "the prefix 0b is not supported";
                return false;
            }
            else if (text.Length > 0 && text[0] == '0')
            {
                Base = 8;
            }
        }

        if (Start >= text.Length)
        {
            reason = "a number has no digit";
            return false;
        }

        for (int i = Start; i < text.Length; i++)
        {
            int Digit = GetDigitValue(text[i]);

            if (Digit < 0 || Digit >= Base)
            {
                reason = char.IsWhiteSpace(text[i]) ? "white space is not supported" : $"'{text[i]}' is not a digit in base {Base}";
                return false;
            }

            value = (value * Base) + Digit;
        }

        reason = string.Empty;
        return true;
    }

    // 0 to 9 for the decimal digits, and 10 to 35 for the letters, whatever their case, or -1 for another character.
    private static int GetDigitValue(char c)
        => c is >= '0' and <= '9' ? c - '0' :
           c is >= 'a' and <= 'z' ? c - 'a' + LetterValue :
           c is >= 'A' and <= 'Z' ? c - 'A' + LetterValue :
           -1;
}
