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
