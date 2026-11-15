// The enums of System.Globalization that the translated code uses, and the functions of the models of char and of the integer types that classify
// characters and parse numbers.

// System.Globalization.NumberStyles, a flags enum: AllowLeadingWhite (1) to AllowCurrencySymbol (0x100), AllowHexSpecifier (0x200) and
// AllowBinarySpecifier (0x400) (see the Enums section of the translation library specification).
newtype u_9aef535b115ecba8 = int32

// System.Globalization.UnicodeCategory, an enum from UppercaseLetter (0) to OtherNotAssigned (29).
newtype u_f0100106b5744417 = int32

// Whether the style is valid to parse an integer: a combination of the flags from AllowLeadingWhite to AllowCurrencySymbol, or AllowHexSpecifier or
// AllowBinarySpecifier, each alone or with AllowLeadingWhite and AllowTrailingWhite. .NET throws ArgumentException for any other value.
predicate IsIntegerNumberStyle(style: u_9aef535b115ecba8)
{
    (0 <= style <= 0x1FF) || (0x200 <= style <= 0x203) || (0x400 <= style <= 0x403)
}

// The code units of s without its trailing null characters, which .NET ignores when it parses a number.
function {:fuel 5} DecimalDigits(s: seq<char16>): seq<char16>
    ensures |DecimalDigits(s)| <= |s|
    decreases |s|
{
    if |s| > 0 && s[|s| - 1] == 0 then DecimalDigits(s[..|s| - 1]) else s
}

// Whether all the code units of s are the ASCII digits '0' to '9'.
predicate {:fuel 5} AreAsciiDigits(s: seq<char16>)
    decreases |s|
{
    |s| == 0 || (0x30 <= s[0] <= 0x39 && AreAsciiDigits(s[1..]))
}

// The value of the ASCII digits of s, in base 10.
function {:fuel 5} DecimalValue(s: seq<char16>): nat
    decreases |s|
{
    if |s| == 0 then 0 else DecimalValue(s[..|s| - 1]) * 10 + (if 0x30 <= s[|s| - 1] <= 0x39 then s[|s| - 1] as int - 0x30 else 0)
}

// Whether s is parsed as an int32 with NumberStyles.None: ASCII digits, at least one, followed by null characters, whose value is in the range of int32.
predicate IsDecimalInt32(s: seq<char16>)
{
    var digits := DecimalDigits(s);
    |digits| > 0 && AreAsciiDigits(digits) && DecimalValue(digits) < 0x8000_0000
}

// The Unicode category of an ASCII character, as char.GetUnicodeCategory gives it.
function AsciiUnicodeCategory(c: char16): u_f0100106b5744417
    requires c < 0x80
{
    if c < 0x20 || c == 0x7F then 14
    else if c == 0x20 then 11
    else if 0x30 <= c <= 0x39 then 8
    else if 0x41 <= c <= 0x5A then 0
    else if 0x61 <= c <= 0x7A then 1
    else if c == 0x24 then 26
    else if c == 0x28 || c == 0x5B || c == 0x7B then 20
    else if c == 0x29 || c == 0x5D || c == 0x7D then 21
    else if c == 0x2B || c == 0x3C || c == 0x3D || c == 0x3E || c == 0x7C || c == 0x7E then 25
    else if c == 0x2D then 19
    else if c == 0x5E || c == 0x60 then 27
    else if c == 0x5F then 18
    else 24
}

// The Unicode category of a code unit that is not ASCII. It depends on the Unicode tables of the runtime, so only its range is specified.
function {:axiom} UnspecifiedUnicodeCategory(c: char16): u_f0100106b5744417
    ensures 0 <= UnspecifiedUnicodeCategory(c) <= 29
