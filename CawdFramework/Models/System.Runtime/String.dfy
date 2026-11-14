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

// The first position from start where p occurs in s, or -1.
function OrdinalIndexOf(s: seq<char16>, p: seq<char16>, start: nat): int
    requires start <= |s|
    ensures -1 <= OrdinalIndexOf(s, p, start) <= |s|
    decreases |s| - start
{
    if start + |p| > |s| then -1
    else if OrdinalStartsWith(s[start..], p) then start
    else if start == |s| then -1
    else OrdinalIndexOf(s, p, start + 1)
}

// The last position before end where p, not empty, occurs in s, or -1.
function OrdinalLastIndexOf(s: seq<char16>, p: seq<char16>, end: nat): int
    requires end <= |s|
    ensures -1 <= OrdinalLastIndexOf(s, p, end) < |s|
    decreases end
{
    if end < |p| || |p| == 0 then -1
    else if OrdinalStartsWith(s[end - |p|..], p) then end - |p|
    else OrdinalLastIndexOf(s, p, end - 1)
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
function TrimStartWhiteSpace(s: seq<char16>): seq<char16>
    ensures |TrimStartWhiteSpace(s)| <= |s|
    decreases |s|
{
    if |s| > 0 && IsWhiteSpaceCharacter(s[0]) then TrimStartWhiteSpace(s[1..]) else s
}

// The code units of s without its trailing white space.
function TrimEndWhiteSpace(s: seq<char16>): seq<char16>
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

// The characters of a string that can be null, with those of an empty string for null.
function StringCharacters(s: t_ea6d3ad5882a4b9b?): seq<char16>
{
    if s == null then [] else s.Value
}

// The string whose characters are the UTF-16 code units of a literal (see the Constants section).
function {:axiom} StringLiteral(s: seq<char16>): t_ea6d3ad5882a4b9b
    requires |s| < 0x8000_0000
    ensures StringLiteral(s).Value == s
