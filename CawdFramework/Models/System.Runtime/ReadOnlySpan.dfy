// System.ReadOnlySpan<T>: a view over memory, translated as a value (see the Spans section of the translation library specification). Its default value,
// y_3cfbd306079e2535, is an empty span. A span over a sequence has the elements of Items, which never change: it is created from a string, an ImmutableArray,
// a collection expression or the arguments of a params parameter. A span over an array has the Count elements of Array from the index Start, and reads them
// from the array, so that a write to the array through another reference is visible, as in C#.
datatype x_3cfbd306079e2535<T> = y_3cfbd306079e2535 | SpanOverSequence(Items: seq<T>) | SpanOverArray(Array: array<T>, Start: int, Count: int)
{
    // The range of a span over an array is in the array, and a span has fewer than 2^31 elements. The length of an array never changes, so this reads no
    // mutable state. The subset type e_3cfbd306079e2535 states it for every value of the type.
    predicate Valid()
    {
        match this
        case y_3cfbd306079e2535 => true
        case SpanOverSequence(items) => |items| < 0x8000_0000
        case SpanOverArray(a, start, count) => 0 <= start && 0 <= count && start + count <= a.Length && count < 0x8000_0000
    }

    // The objects whose state the elements depend on.
    function Objects(): set<object>
    {
        if SpanOverArray? then {Array} else {}
    }

    // The span over a sequence, for collection expressions and the arguments of params parameters (see the Spread Elements section of the translation library
    // specification). As for the other collections, a sequence too long for a span is an exit with an exception in C#, so the bound is an axiom.
    static function {:axiom} FromElements(items: seq<T>): e_3cfbd306079e2535<T>
        ensures FromElements(items) == SpanOverSequence(items)

    // The implicit span conversion from an array: a null array gives the empty span. Arrays are created with int32 lengths, as for ArrayLength.
    static function {:axiom} FromArray(a: array?<T>): e_3cfbd306079e2535<T>
        ensures a == null ==> FromArray(a) == y_3cfbd306079e2535
        ensures a != null ==> FromArray(a) == SpanOverArray(a, 0, a.Length)

    // The implicit span conversion from a string to ReadOnlySpan<char>: a null string gives the empty span. It is called on x_3cfbd306079e2535<char16>.
    static function FromString(s: t_ea6d3ad5882a4b9b?): e_3cfbd306079e2535<char16>
    {
        if s == null then y_3cfbd306079e2535 else SpanOverSequence(s.Value)
    }

    // The elements of the span, in order.
    function Elements(): BoundedSeq<T>
        requires Valid()
        reads Objects()
    {
        match this
        case y_3cfbd306079e2535 => []
        case SpanOverSequence(items) => items
        case SpanOverArray(a, start, count) => a[start..start + count]
    }

    // get_Length: the length of a span never changes, even for a span over an array.
    function m_be29c176ca8e71c5(): int32
        requires Valid()
    {
        match this
        case y_3cfbd306079e2535 => 0
        case SpanOverSequence(items) => |items| as int32
        case SpanOverArray(_, _, count) => count as int32
    }

    // get_IsEmpty.
    function m_73ef0feffe790246(): bool
        requires Valid()
    {
        m_be29c176ca8e71c5() == 0
    }

    // get_Item(System.Int32): IndexOutOfRangeException is a precondition.
    function m_6e1a0409b6d2f3f1(index: int32): T
        requires Valid()
        requires 0 <= index < m_be29c176ca8e71c5()
        reads Objects()
    {
        Elements()[index]
    }

    // Slice(System.Int32,System.Int32): ArgumentOutOfRangeException is a precondition. The result views the same memory.
    function m_d9a1e5884cefaf93(start: int32, length: int32): e_3cfbd306079e2535<T>
        requires Valid()
        requires 0 <= start && 0 <= length && start as int + length as int <= m_be29c176ca8e71c5() as int
    {
        match this
        case y_3cfbd306079e2535 => y_3cfbd306079e2535
        case SpanOverSequence(items) => SpanOverSequence(items[start..start as int + length as int])
        case SpanOverArray(a, s, _) => SpanOverArray(a, s + start as int, length as int)
    }

    // Slice(System.Int32): ArgumentOutOfRangeException is a precondition.
    function m_c4e3ac192c7b55bf(start: int32): e_3cfbd306079e2535<T>
        requires Valid()
        requires 0 <= start <= m_be29c176ca8e71c5()
    {
        m_d9a1e5884cefaf93(start, m_be29c176ca8e71c5() - start)
    }

    // ToArray: a new array with the elements of the span.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        requires Valid()
        ensures fresh(result) && result[..] == Elements()
    {
        var items := Elements();
        result := new T[|items|](i requires 0 <= i < |items| => items[i]);
    }
}

// The valid spans: the type of every span of the translated code.
type e_3cfbd306079e2535<T> = x: x_3cfbd306079e2535<T> | x.Valid() witness y_3cfbd306079e2535
