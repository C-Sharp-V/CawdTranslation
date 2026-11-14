// System.MemoryExtensions: the extension methods of spans that the translated code uses (see the Spans section of the translation library specification).
trait t_9f99d7bcaae6ab00 extends object
{
    // AsSpan(System.String): the span over the characters of the string, empty for a null string.
    static function m_975c8a486a057e97(text: t_ea6d3ad5882a4b9b?): e_3cfbd306079e2535<char16>
    {
        x_3cfbd306079e2535<char16>.FromString(text)
    }

    // ContainsAnyExcept``1(System.ReadOnlySpan{``0},``0): whether an element is not equal to the value. The elements are compared with the equality of Dafny,
    // which is that of .NET for the types that the translated code uses here, such as char. The definition is recursive, so that Dafny can evaluate it on
    // the characters of literals.
    static function m_69f3eef14d05477f<T(==)>(span: e_3cfbd306079e2535<T>, value: T): bool
        reads span.Objects()
    {
        SequenceContainsAnyExcept(span.Elements(), value)
    }

    // ContainsAnyExceptInRange``1(System.ReadOnlySpan{``0},``0,``0): whether an element is outside the range. The order of T is not known to Dafny, so the
    // result is not specified.
    static function {:axiom} m_9a2a5277c90d7412<T>(span: e_3cfbd306079e2535<T>, lowInclusive: T, highInclusive: T): bool
        reads span.Objects()
}

// Whether an element of the sequence is not equal to the value, defined recursively so that Dafny can evaluate it on literals.
function SequenceContainsAnyExcept<T(==)>(s: seq<T>, value: T): bool
{
    |s| > 0 && (s[0] != value || SequenceContainsAnyExcept(s[1..], value))
}
