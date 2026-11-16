// System.MemoryExtensions: the extension methods of spans that the translated code uses (see the Spans section of the translation library specification).
trait t_9f99d7bcaae6ab00 extends object
{
    // AsSpan(System.String): the span over the characters of the string, empty for a null string.
    static function m_975c8a486a057e97(text: t_ea6d3ad5882a4b9b?): e_3cfbd306079e2535<char16>
    {
        x_3cfbd306079e2535<char16>.FromString(text)
    }

    // AsSpan(System.String,System.Int32): the span over the characters of the string from the start index. ArgumentOutOfRangeException, for a start index
    // out of range, is a precondition; a null string has only the start index 0.
    static function m_3fc3dc93a4605e99(text: t_ea6d3ad5882a4b9b?, start: int32): e_3cfbd306079e2535<char16>
        requires 0 <= start as int <= |StringCharacters(text)|
    {
        if text == null then y_3cfbd306079e2535 else SpanOverSequence(text.Value[start..])
    }

    // AsSpan(System.String,System.Int32,System.Int32): the span over length characters of the string from the start index. ArgumentOutOfRangeException,
    // for a range out of the string, is a precondition; a null string has only the empty range at 0.
    static function m_4d0c53c68962d20f(text: t_ea6d3ad5882a4b9b?, start: int32, length: int32): e_3cfbd306079e2535<char16>
        requires 0 <= start && 0 <= length && start as int + length as int <= |StringCharacters(text)|
    {
        if text == null then y_3cfbd306079e2535 else SpanOverSequence(text.Value[start..start as int + length as int])
    }

    // AsSpan``1(``0[]): the span over the elements of the array, empty for a null array, as the implicit span conversion.
    static function m_668616b3f06783de<T>(a: array?<T>): e_8065e2470db05b1c<T>
    {
        x_8065e2470db05b1c<T>.FromArray(a)
    }

    // AsSpan``1(``0[],System.Int32): the span over the elements of the array from the start index. ArgumentOutOfRangeException, for a start index out of
    // range, is a precondition; a null array has only the start index 0. The span is a slice of the span over the array, whose length is known to be valid.
    static function m_e3ebc037f58a92a1<T>(a: array?<T>, start: int32): e_8065e2470db05b1c<T>
        requires 0 <= start as int <= (if a == null then 0 else a.Length)
    {
        x_8065e2470db05b1c<T>.FromArray(a).m_c4e3ac192c7b55bf(start)
    }

    // AsSpan``1(``0[],System.Int32,System.Int32): the span over length elements of the array from the start index. ArgumentOutOfRangeException, for a range
    // out of the array, is a precondition; a null array has only the empty range at 0.
    static function m_56d2b3c28702633c<T>(a: array?<T>, start: int32, length: int32): e_8065e2470db05b1c<T>
        requires 0 <= start && 0 <= length && start as int + length as int <= (if a == null then 0 else a.Length)
    {
        x_8065e2470db05b1c<T>.FromArray(a).m_d9a1e5884cefaf93(start, length)
    }

    // StartsWith(System.ReadOnlySpan{System.Char},System.ReadOnlySpan{System.Char},System.StringComparison), as String.StartsWith with a comparison:
    // ArgumentException, for a comparison that is not a member of the enum, is a precondition. The result is specified for Ordinal, and an ordinal match is
    // also a match for OrdinalIgnoreCase.
    static function {:axiom} m_7030a1e2bcd19de8(span: e_3cfbd306079e2535<char16>, value: e_3cfbd306079e2535<char16>, comparisonType: u_b07e4a7c58ca7624): bool
        requires 0 <= comparisonType <= 5
        reads span.Objects(), value.Objects()
        ensures comparisonType == 4 ==> (m_7030a1e2bcd19de8(span, value, comparisonType) <==> OrdinalStartsWith(span.Elements(), value.Elements()))
        ensures comparisonType == 5 && OrdinalStartsWith(span.Elements(), value.Elements()) ==> m_7030a1e2bcd19de8(span, value, comparisonType)

    // ContainsAnyExcept``1(System.ReadOnlySpan{``0},``0):whether an element is not equal to the value. The elements are compared with the equality of Dafny,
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
