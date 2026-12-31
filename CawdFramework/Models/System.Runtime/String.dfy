// System.String: an immutable object whose characters are its Value field (see the Strings section of the translation library specification).
// The bound on the length of a string is an axiom: a concatenation that would exceed it throws OutOfMemoryException in C#, and is treated as an exit with
// an exception.
trait t_ea6d3ad5882a4b9b extends object
{
    const Value: BoundedSeq<char16>

    // The characters of the string, for foreach statements, spread elements and LINQ.
    function Elements(): BoundedSeq<char16>
    {
        Value
    }

    // get_Length.
    function m_be29c176ca8e71c5(): int32
    {
        |Value| as int32
    }

    // get_Chars(System.Int32): IndexOutOfRangeException is a precondition.
    function m_fc4f7172a838f47a(index: int32): char16
        requires 0 <= index as int < |Value|
    {
        Value[index]
    }

    // IndexOf(System.Char,System.Int32): ArgumentOutOfRangeException, for a start index out of range, is a precondition. The first ordinal position from the
    // start index, or -1.
    function m_d6d73dd477dba6be(value: char16, startIndex: int32): int32
        requires 0 <= startIndex as int <= |Value|
    {
        OrdinalIndexOf(Value, [value], startIndex as int) as int32
    }

    // LastIndexOf(System.Char), which is ordinal: the last position of the character, or -1.
    function m_7ca1b6789b5c2683(value: char16): int32
    {
        OrdinalLastIndexOf(Value, [value], |Value|) as int32
    }

    // IndexOfAny(System.Char[]), which is ordinal: the first position of one of the characters, or -1. ArgumentNullException, for a null array, cannot happen
    // since the parameter is not nullable.
    function m_2c7eacfef1cba8ff(anyOf: array<char16>): int32
        reads anyOf
    {
        OrdinalIndexOfAny(Value, anyOf[..], 0) as int32
    }

    // Split(System.Char,System.StringSplitOptions), which is ordinal: a new array with the entries of the string. ArgumentException, for options that are
    // not a combination of RemoveEmptyEntries (1) and TrimEntries (2), is a precondition.
    method m_3435ea06e6787702(separator: char16, options: u_781c1044d440898e) returns (result: array<t_ea6d3ad5882a4b9b>)
        requires 0 <= options <= 3
        ensures fresh(result)
        ensures result.Length == |SplitEntries(Value, separator, options)|
        ensures forall i :: 0 <= i < result.Length ==> result[i].Value == SplitEntries(Value, separator, options)[i]
        ensures options == 0 ==> result[..] == SplitText(this, separator)

    // Split(System.Char[]), which is ordinal: a new array with the pieces of the string between the separators, or between white space for a null or empty
    // array, as char.IsWhiteSpace classifies it.
    method m_8b2836e083e67f10(separator: array?<char16>) returns (result: array<t_ea6d3ad5882a4b9b>)
        ensures fresh(result)
        ensures result.Length == |SplitPiecesAny(Value, SeparatorCharacters(separator))|
        ensures forall i :: 0 <= i < result.Length ==> result[i].Value == SplitPiecesAny(Value, SeparatorCharacters(separator))[i]
        ensures separator != null && separator.Length == 1 ==> result[..] == SplitText(this, separator[0])

    // #ctor(System.Char,System.Int32): the character repeated count times, a framework function since a string has no identity that the translated code can
    // observe. ArgumentOutOfRangeException, for a negative count, is a precondition.
    static function {:axiom} n_0f4e47e3dfaf10d9(c: char16, count: int32): t_ea6d3ad5882a4b9b
        requires 0 <= count
        ensures n_0f4e47e3dfaf10d9(c, count).Value == RepeatCharacter(c, count as nat)

    // Trim: the string without its leading and trailing white space, as char.IsWhiteSpace classifies it.
    function {:axiom} m_aaa5478b266f283f(): t_ea6d3ad5882a4b9b
        ensures m_aaa5478b266f283f().Value == TrimWhiteSpace(Value)

    // Substring(System.Int32): ArgumentOutOfRangeException is a precondition.
    function {:axiom} m_25421f295a961fa6(startIndex: int32): t_ea6d3ad5882a4b9b
        requires 0 <= startIndex as int <= |Value|
        ensures m_25421f295a961fa6(startIndex).Value == Value[startIndex..]

    // Substring(System.Int32,System.Int32): ArgumentOutOfRangeException is a precondition.
    function {:axiom} m_e82bea43e9a7082c(startIndex: int32, length: int32): t_ea6d3ad5882a4b9b
        requires 0 <= startIndex && 0 <= length && startIndex as int + length as int <= |Value|
        ensures m_e82bea43e9a7082c(startIndex, length).Value == Value[startIndex..startIndex as int + length as int]

    // op_Equality(System.String,System.String): the strings have the same characters, or are both null.
    static function m_0d3d16036dbaaf31(a: t_ea6d3ad5882a4b9b?, b: t_ea6d3ad5882a4b9b?): bool
    {
        if a == null || b == null then a == b else a.Value == b.Value
    }

    // op_Inequality(System.String,System.String).
    static function m_83c5c781995b0d9b(a: t_ea6d3ad5882a4b9b?, b: t_ea6d3ad5882a4b9b?): bool
    {
        !m_0d3d16036dbaaf31(a, b)
    }

    // Concat(System.String,System.String): a null string is concatenated as an empty string.
    static function {:axiom} m_e898c0a0434a008e(str0: t_ea6d3ad5882a4b9b?, str1: t_ea6d3ad5882a4b9b?): t_ea6d3ad5882a4b9b
        ensures m_e898c0a0434a008e(str0, str1).Value == StringCharacters(str0) + StringCharacters(str1)

    // Join(System.Char,System.String[]): the strings separated by the character, with a null string joined as an empty string. ArgumentNullException, for a
    // null array, cannot happen since the parameter is not nullable. As for Concat, a result too long for a string is an exit with an exception in C#.
    static function {:axiom} m_f7f98eb983272537(separator: char16, value: array<t_ea6d3ad5882a4b9b?>): t_ea6d3ad5882a4b9b
        reads value
        ensures m_f7f98eb983272537(separator, value).Value == JoinCharacters(separator, value[..])

    // CompareOrdinal(System.String,System.String): only the sign of the result is specified. The code units are compared in order, a null string is less
    // than any other string, and two null strings are equal.
    static function {:axiom} m_2253f859cdc6f258(strA: t_ea6d3ad5882a4b9b?, strB: t_ea6d3ad5882a4b9b?): int32
        ensures strA == null && strB == null ==> m_2253f859cdc6f258(strA, strB) == 0
        ensures strA == null && strB != null ==> m_2253f859cdc6f258(strA, strB) < 0
        ensures strA != null && strB == null ==> m_2253f859cdc6f258(strA, strB) > 0
        ensures strA != null && strB != null ==> (m_2253f859cdc6f258(strA, strB) == 0 <==> strA.Value == strB.Value)
        ensures strA != null && strB != null ==> (m_2253f859cdc6f258(strA, strB) < 0 <==> OrdinalLess(strA.Value, strB.Value))

    // IsNullOrEmpty(System.String).
    static function m_ec945b784c7284f3(value: t_ea6d3ad5882a4b9b?): bool
    {
        value == null || |value.Value| == 0
    }

    // StartsWith(System.String,System.StringComparison): ArgumentException, for a comparison that is not a member of the enum, is a precondition. The result
    // is specified for Ordinal, and an ordinal match is also a match for OrdinalIgnoreCase.
    function {:axiom} m_86ce583b928860a8(value: t_ea6d3ad5882a4b9b, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> (m_86ce583b928860a8(value, comparisonType) <==> OrdinalStartsWith(Value, value.Value))
        ensures comparisonType == 5 && OrdinalStartsWith(Value, value.Value) ==> m_86ce583b928860a8(value, comparisonType)

    // EndsWith(System.String,System.StringComparison), as StartsWith.
    function {:axiom} m_d842598c61c4fbb4(value: t_ea6d3ad5882a4b9b, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> (m_d842598c61c4fbb4(value, comparisonType) <==> OrdinalEndsWith(Value, value.Value))
        ensures comparisonType == 5 && OrdinalEndsWith(Value, value.Value) ==> m_d842598c61c4fbb4(value, comparisonType)

    // Contains(System.String,System.StringComparison), as StartsWith.
    function {:axiom} m_5b39bd72cf2ea2c8(value: t_ea6d3ad5882a4b9b, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> (m_5b39bd72cf2ea2c8(value, comparisonType) <==> OrdinalContains(Value, value.Value))
        ensures comparisonType == 5 && OrdinalContains(Value, value.Value) ==> m_5b39bd72cf2ea2c8(value, comparisonType)

    // IndexOf(System.String,System.StringComparison): the first ordinal match for Ordinal, and a position in the string or -1 otherwise. A body, rather than a
    // postcondition, lets Dafny evaluate the ordinal position on the characters of literals.
    function m_0c11a71593ade9f9(value: t_ea6d3ad5882a4b9b, comparisonType: u_b07e4a7c58ca7624): int32
        requires 0 <= comparisonType <= 5
    {
        if comparisonType == 4 then OrdinalIndexOf(Value, value.Value, 0) as int32 else UnspecifiedPosition(Value, value.Value, comparisonType, 0)
    }

    // IndexOf(System.String,System.Int32,System.StringComparison): ArgumentOutOfRangeException, for a start index out of range, is a precondition. The first
    // ordinal match from the start index for Ordinal, and a position in the string or -1 otherwise.
    function m_d3693fedafe4104c(value: t_ea6d3ad5882a4b9b, startIndex: int32, comparisonType: u_b07e4a7c58ca7624): int32
        requires 0 <= startIndex as int <= |Value|
        requires 0 <= comparisonType <= 5
    {
        if comparisonType == 4 then OrdinalIndexOf(Value, value.Value, startIndex as int) as int32 else UnspecifiedPosition(Value, value.Value, comparisonType, 3)
    }

    // LastIndexOf(System.String,System.StringComparison): the last ordinal match of a value that is not empty for Ordinal, and a position in the string or -1
    // otherwise.
    function m_0ab52c896240c938(value: t_ea6d3ad5882a4b9b, comparisonType: u_b07e4a7c58ca7624): int32
        requires 0 <= comparisonType <= 5
    {
        if comparisonType == 4 && |value.Value| > 0 then OrdinalLastIndexOf(Value, value.Value, |Value|) as int32 else UnspecifiedPosition(Value, value.Value, comparisonType, 1)
    }

    // Equals(System.String,System.StringComparison): specified for Ordinal; for any comparison, a string equals the same characters, and not null.
    function {:axiom} m_eb668498632a003c(value: t_ea6d3ad5882a4b9b?, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> (m_eb668498632a003c(value, comparisonType) <==> value != null && Value == value.Value)
        ensures value != null && Value == value.Value ==> m_eb668498632a003c(value, comparisonType)
        ensures value == null ==> !m_eb668498632a003c(value, comparisonType)

    // Equals(System.String,System.String,System.StringComparison), as the instance Equals, with two null strings equal.
    static function {:axiom} m_3759c729e2151acc(a: t_ea6d3ad5882a4b9b?, b: t_ea6d3ad5882a4b9b?, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> (m_3759c729e2151acc(a, b, comparisonType) <==> m_0d3d16036dbaaf31(a, b))
        ensures m_0d3d16036dbaaf31(a, b) ==> m_3759c729e2151acc(a, b, comparisonType)
        ensures (a == null) != (b == null) ==> !m_3759c729e2151acc(a, b, comparisonType)

    // StartsWith(System.Char), which is ordinal.
    function m_b9caf54de7ace937(value: char16): bool
    {
        |Value| > 0 && Value[0] == value
    }

    // EndsWith(System.Char), which is ordinal.
    function m_1268832e85b34c14(value: char16): bool
    {
        |Value| > 0 && Value[|Value| - 1] == value
    }

    // Contains(System.Char), which is ordinal.
    function m_6c15df42b9ceb994(value: char16): bool
    {
        value in Value
    }

    // IndexOf(System.Char), which is ordinal.
    function m_6b6753c206f96c51(value: char16): int32
    {
        OrdinalIndexOf(Value, [value], 0) as int32
    }

    // IndexOf(System.Char,System.StringComparison): the first ordinal match for Ordinal, and a position in the string or -1 otherwise.
    function m_7edb90aa2c082e14(value: char16, comparisonType: u_b07e4a7c58ca7624): int32
        requires 0 <= comparisonType <= 5
    {
        if comparisonType == 4 then OrdinalIndexOf(Value, [value], 0) as int32 else UnspecifiedPosition(Value, [value], comparisonType, 2)
    }

    // Contains(System.Char,System.StringComparison): an ordinal match for Ordinal, and a result that is only partly specified otherwise.
    function m_0b2f95f659013d71(value: char16, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
    {
        if comparisonType == 4 then value in Value else UnspecifiedContains(Value, value, comparisonType)
    }

    // Replace(System.String,System.String,System.StringComparison): ArgumentException, for an empty oldValue or a comparison that is not a member of the
    // enum, is a precondition. The result is specified for Ordinal. As for Concat, a result too long for a string is an exit with an exception in C#.
    function {:axiom} m_cebbde1db00efdef(oldValue: t_ea6d3ad5882a4b9b, newValue: t_ea6d3ad5882a4b9b?, comparisonType: u_b07e4a7c58ca7624): t_ea6d3ad5882a4b9b
        requires |oldValue.Value| > 0
        requires 0 <= comparisonType <= 5
        ensures comparisonType == 4 ==> m_cebbde1db00efdef(oldValue, newValue, comparisonType).Value == OrdinalReplace(Value, oldValue.Value, StringCharacters(newValue))

    // Replace(System.String,System.String), which is ordinal.
    function {:axiom} m_65a0d76636dcbf1a(oldValue: t_ea6d3ad5882a4b9b, newValue: t_ea6d3ad5882a4b9b?): t_ea6d3ad5882a4b9b
        requires |oldValue.Value| > 0
        ensures m_65a0d76636dcbf1a(oldValue, newValue).Value == OrdinalReplace(Value, oldValue.Value, StringCharacters(newValue))

    // Replace(System.Char,System.Char), which is ordinal.
    function {:axiom} m_6d086c3e64a21942(oldChar: char16, newChar: char16): t_ea6d3ad5882a4b9b
        ensures m_6d086c3e64a21942(oldChar, newChar).Value == OrdinalReplaceChar(Value, oldChar, newChar)
}

// System.StringComparison, an enum: CurrentCulture (0), CurrentCultureIgnoreCase (1), InvariantCulture (2), InvariantCultureIgnoreCase (3), Ordinal (4) and
// OrdinalIgnoreCase (5) (see the Enums section).
newtype u_b07e4a7c58ca7624 = int32

// System.StringSplitOptions, a flags enum: None (0), RemoveEmptyEntries (1) and TrimEntries (2).
newtype u_781c1044d440898e = int32

// Whether p is a prefix of s, comparing the UTF-16 code units. The definitions are recursive on the code units, rather than comparisons of slices or
// quantifiers, so that Dafny can evaluate them on the characters of literals.
predicate OrdinalStartsWith(s: seq<char16>, p: seq<char16>)
    decreases |p|
{
    |p| == 0 || (|s| > 0 && s[0] == p[0] && OrdinalStartsWith(s[1..], p[1..]))
}

// Whether p is a suffix of s, comparing the UTF-16 code units.
predicate OrdinalEndsWith(s: seq<char16>, p: seq<char16>)
{
    |p| <= |s| && OrdinalStartsWith(s[|s| - |p|..], p)
}

// Whether p occurs in s, comparing the UTF-16 code units.
predicate OrdinalContains(s: seq<char16>, p: seq<char16>)
    decreases |s|
{
    OrdinalStartsWith(s, p) || (|s| > 0 && OrdinalContains(s[1..], p))
}

// The first position from start where p occurs in s, or -1. The occurrence is entirely in s.
function OrdinalIndexOf(s: seq<char16>, p: seq<char16>, start: nat): int
    requires start <= |s|
    ensures -1 <= OrdinalIndexOf(s, p, start) <= |s|
    ensures OrdinalIndexOf(s, p, start) >= 0 ==> start <= OrdinalIndexOf(s, p, start) <= |s| - |p|
    decreases |s| - start
{
    if start + |p| > |s| then -1
    else if OrdinalStartsWith(s[start..], p) then start
    else if start == |s| then -1
    else OrdinalIndexOf(s, p, start + 1)
}

// The last position where p, not empty, occurs in s before end, or -1. The occurrence is entirely before end.
function {:fuel 5} OrdinalLastIndexOf(s: seq<char16>, p: seq<char16>, end: nat): int
    requires end <= |s|
    ensures -1 <= OrdinalLastIndexOf(s, p, end) < |s|
    ensures OrdinalLastIndexOf(s, p, end) >= 0 ==> OrdinalLastIndexOf(s, p, end) <= end - |p|
    decreases end
{
    if end < |p| || |p| == 0 then -1
    else if OrdinalStartsWith(s[end - |p|..], p) then end - |p|
    else OrdinalLastIndexOf(s, p, end - 1)
}

// The first position from start of a code unit of s that is in any, or -1.
function {:fuel 5} OrdinalIndexOfAny(s: seq<char16>, any: seq<char16>, start: nat): int
    requires start <= |s|
    ensures -1 <= OrdinalIndexOfAny(s, any, start) < |s|
    ensures OrdinalIndexOfAny(s, any, start) >= 0 ==> start <= OrdinalIndexOfAny(s, any, start)
    decreases |s| - start
{
    if start == |s| then -1
    else if IsAnyOf(s[start], any) then start
    else OrdinalIndexOfAny(s, any, start + 1)
}

// Whether c is one of the code units of any, defined recursively so that Dafny can evaluate it on the elements of an array.
predicate {:fuel 5} IsAnyOf(c: char16, any: seq<char16>)
    decreases |any|
{
    |any| > 0 && (any[0] == c || IsAnyOf(c, any[1..]))
}

// The pieces of s between the occurrences of the separator c: one more than the number of occurrences.
function {:fuel 5} SplitPieces(s: seq<char16>, c: char16): seq<seq<char16>>
    ensures |SplitPieces(s, c)| > 0
    decreases |s|
{
    if |s| == 0 then [[]]
    else if s[0] == c then [[]] + SplitPieces(s[1..], c)
    else var rest := SplitPieces(s[1..], c); [[s[0]] + rest[0]] + rest[1..]
}

// The pieces, without their leading and trailing white space if trim is true, and without the empty ones if removeEmpty is true.
function {:fuel 5} SplitFilter(pieces: seq<seq<char16>>, removeEmpty: bool, trim: bool): seq<seq<char16>>
    decreases |pieces|
{
    if |pieces| == 0 then []
    else
        var entry := if trim then TrimWhiteSpace(pieces[0]) else pieces[0];
        (if removeEmpty && |entry| == 0 then [] else [entry]) + SplitFilter(pieces[1..], removeEmpty, trim)
}

// The entries of String.Split with a character separator and options, a combination of RemoveEmptyEntries (1) and TrimEntries (2).
function SplitEntries(s: seq<char16>, c: char16, options: u_781c1044d440898e): seq<seq<char16>>
    requires 0 <= options <= 3
{
    SplitFilter(SplitPieces(s, c), options == 1 || options == 3, options == 2 || options == 3)
}

// The separators of String.Split with an array: its characters, or none for a null array, which, as an empty array, splits at white space.
function SeparatorCharacters(separator: array?<char16>): seq<char16>
    reads separator
{
    if separator == null then [] else separator[..]
}

// Whether c separates the pieces of String.Split with an array of separators: one of them, or white space if there is none.
predicate IsSplitSeparator(c: char16, separators: seq<char16>)
{
    if |separators| == 0 then IsWhiteSpaceCharacter(c) else IsAnyOf(c, separators)
}

// The pieces of s between the separators: one more than the number of separators in s.
function {:fuel 5} SplitPiecesAny(s: seq<char16>, separators: seq<char16>): seq<seq<char16>>
    ensures |SplitPiecesAny(s, separators)| > 0
    decreases |s|
{
    if |s| == 0 then [[]]
    else if IsSplitSeparator(s[0], separators) then [[]] + SplitPiecesAny(s[1..], separators)
    else var rest := SplitPiecesAny(s[1..], separators); [[s[0]] + rest[0]] + rest[1..]
}

// The character c repeated count times.
function {:fuel 5} RepeatCharacter(c: char16, count: nat): seq<char16>
    ensures |RepeatCharacter(c, count)| == count
{
    if count == 0 then [] else [c] + RepeatCharacter(c, count - 1)
}

// The characters of the strings, separated by the character c, with a null string as an empty string.
function {:fuel 5} JoinCharacters(c: char16, strings: seq<t_ea6d3ad5882a4b9b?>): seq<char16>
    decreases |strings|
{
    if |strings| == 0 then []
    else if |strings| == 1 then StringCharacters(strings[0])
    else StringCharacters(strings[0]) + [c] + JoinCharacters(c, strings[1..])
}

// A position in s, or -1, for a comparison that is not specified: member tells IndexOf (0), LastIndexOf (1) and IndexOf with a character (2) apart.
function {:axiom} UnspecifiedPosition(s: seq<char16>, p: seq<char16>, comparisonType: u_b07e4a7c58ca7624, member: int): int32
    requires |s| < 0x8000_0000
    ensures -1 <= UnspecifiedPosition(s, p, comparisonType, member) as int <= |s|

// Whether s contains c, for a comparison other than Ordinal: an ordinal match is also a match for OrdinalIgnoreCase.
function {:axiom} UnspecifiedContains(s: seq<char16>, c: char16, comparisonType: u_b07e4a7c58ca7624): bool
    ensures comparisonType == 5 && c in s ==> UnspecifiedContains(s, c, comparisonType)

// The code units of s with each occurrence of p, not empty, replaced with r, from left to right.
function OrdinalReplace(s: seq<char16>, p: seq<char16>, r: seq<char16>): seq<char16>
    requires |p| > 0
    decreases |s|
{
    if |s| == 0 then []
    else if |p| <= |s| && OrdinalStartsWith(s, p) then r + OrdinalReplace(s[|p|..], p, r)
    else [s[0]] + OrdinalReplace(s[1..], p, r)
}

// The code units of s with each occurrence of c replaced with r.
function OrdinalReplaceChar(s: seq<char16>, c: char16, r: char16): seq<char16>
    decreases |s|
{
    if |s| == 0 then [] else [if s[0] == c then r else s[0]] + OrdinalReplaceChar(s[1..], c, r)
}

// Whether c is white space, as char.IsWhiteSpace classifies it: the code units of the Unicode categories SpaceSeparator, LineSeparator and
// ParagraphSeparator, and U+0009 to U+000D, U+0085 and U+00A0.
predicate IsWhiteSpaceCharacter(c: char16)
{
    (0x09 <= c <= 0x0D) || c == 0x20 || c == 0x85 || c == 0xA0 || c == 0x1680 || (0x2000 <= c <= 0x200A) || c == 0x2028 || c == 0x2029 || c == 0x202F ||
    c == 0x205F || c == 0x3000
}

// The code units of s without its leading white space.
function {:fuel 5} TrimStartWhiteSpace(s: seq<char16>): seq<char16>
    ensures |TrimStartWhiteSpace(s)| <= |s|
    decreases |s|
{
    if |s| > 0 && IsWhiteSpaceCharacter(s[0]) then TrimStartWhiteSpace(s[1..]) else s
}

// The code units of s without its trailing white space.
function {:fuel 5} TrimEndWhiteSpace(s: seq<char16>): seq<char16>
    ensures |TrimEndWhiteSpace(s)| <= |s|
    decreases |s|
{
    if |s| > 0 && IsWhiteSpaceCharacter(s[|s| - 1]) then TrimEndWhiteSpace(s[..|s| - 1]) else s
}

// The code units of s without its leading and trailing white space, as String.Trim removes them.
function TrimWhiteSpace(s: seq<char16>): seq<char16>
    ensures |TrimWhiteSpace(s)| <= |s|
{
    TrimEndWhiteSpace(TrimStartWhiteSpace(s))
}

// The ASCII digits of n, in base 10, without leading zeros.
function {:fuel 5} DecimalText(n: nat): seq<char16>
    ensures |DecimalText(n)| > 0
{
    if n < 10 then [(0x30 + n) as char16] else DecimalText(n / 10) + [(0x30 + n % 10) as char16]
}

// The text of an integer hole of an interpolated string (see the Interpolated Strings section of the translation library specification), formatted with
// the current culture and the default format: the ASCII digits of a non-negative value, without group separators, whatever the culture, and, for a
// negative value, the digits of its absolute value after the negative sign of the culture, which is not specified. As a function, it gives the same text
// for the same value, even if the current culture changes between two evaluations.
function {:axiom} IntegerText(n: int): t_ea6d3ad5882a4b9b
    ensures n >= 0 ==> IntegerText(n).Value == DecimalText(n)
    ensures n < 0 ==> OrdinalEndsWith(IntegerText(n).Value, DecimalText(-n))

// Whether s is before t in the order of their code units: a prefix is before a longer sequence.
predicate {:fuel 5} OrdinalLess(s: seq<char16>, t: seq<char16>)
    decreases |s|
{
    if |s| == 0 then |t| > 0 else |t| > 0 && (s[0] < t[0] || (s[0] == t[0] && OrdinalLess(s[1..], t[1..])))
}

// The characters of a string that can be null, with those of an empty string for null.
function StringCharacters(s: t_ea6d3ad5882a4b9b?): seq<char16>
{
    if s == null then [] else s.Value
}

// The string whose characters are the UTF-16 code units of a literal (see the Constants section).
function {:axiom} StringLiteral(s: seq<char16>): t_ea6d3ad5882a4b9b
    requires |s| < 0x8000_0000
    ensures StringLiteral(s).Value == s
