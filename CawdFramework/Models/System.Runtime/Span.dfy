// System.Span<T>: a view over memory that it can write, translated as a value (see the Spans section of the translation library specification). Its default
// value, y_8065e2470db05b1c, is an empty span. Otherwise, it has the Count elements of Array from the index Start: the memory of a span is always an array,
// since a buffer of stackalloc or of a collection expression is translated as a new array. The constructor has a name of its own, since it is in the same
// module as the constructors of ReadOnlySpan<T>.
datatype x_8065e2470db05b1c<T> = y_8065e2470db05b1c | WritableSpan(Array: array<T>, Start: int, Count: int)
{
    // The range of the span is in the array, and a span has fewer than 2^31 elements. The length of an array never changes, so this reads no mutable state.
    // The subset type e_8065e2470db05b1c states it for every value of the type.
    predicate Valid()
    {
        match this
        case y_8065e2470db05b1c => true
        case WritableSpan(a, start, count) => 0 <= start && 0 <= count && start + count <= a.Length && count < 0x8000_0000
    }

    // The objects whose state the elements depend on.
    function Objects(): set<object>
    {
        if WritableSpan? then {Array} else {}
    }

    // The implicit span conversion from an array: a null array gives the empty span. Arrays are created with int32 lengths, as for ArrayLength.
    static function {:axiom} FromArray(a: array?<T>): e_8065e2470db05b1c<T>
        ensures a == null ==> FromArray(a) == y_8065e2470db05b1c
        ensures a != null ==> FromArray(a) == WritableSpan(a, 0, a.Length)

    // The elements of the span, in order.
    function Elements(): BoundedSeq<T>
        requires Valid()
        reads Objects()
    {
        match this
        case y_8065e2470db05b1c => []
        case WritableSpan(a, start, count) => a[start..start + count]
    }

    // get_Length: the length of a span never changes.
    function m_be29c176ca8e71c5(): int32
        requires Valid()
    {
        match this
        case y_8065e2470db05b1c => 0
        case WritableSpan(_, _, count) => count as int32
    }

    // get_IsEmpty.
    function m_73ef0feffe790246(): bool
        requires Valid()
    {
        m_be29c176ca8e71c5() == 0
    }

    // get_Item(System.Int32), read as a value: IndexOutOfRangeException is a precondition.
    function m_6e1a0409b6d2f3f1(index: int32): T
        requires Valid()
        requires 0 <= index < m_be29c176ca8e71c5()
        reads Objects()
    {
        Elements()[index]
    }

    // The write of an element through the reference that the indexer returns: IndexOutOfRangeException is a precondition. The postconditions name the element
    // of the array, so that a write through a slice is known in the array and in the other spans over it.
    method SetItem(index: int32, value: T)
        requires Valid()
        requires 0 <= index < m_be29c176ca8e71c5()
        modifies Objects()
        ensures Elements() == old(Elements())[index as int := value]
        ensures WritableSpan? ==> Array[Start + index as int] == value && forall i :: 0 <= i < Array.Length && i != Start + index as int ==> Array[i] == old(Array[i])
    {
        match this
        case WritableSpan(a, start, _) => a[start + index as int] := value;
    }

    // Slice(System.Int32,System.Int32): ArgumentOutOfRangeException is a precondition. The result views the same memory.
    function m_d9a1e5884cefaf93(start: int32, length: int32): e_8065e2470db05b1c<T>
        requires Valid()
        requires 0 <= start && 0 <= length && start as int + length as int <= m_be29c176ca8e71c5() as int
    {
        match this
        case y_8065e2470db05b1c => y_8065e2470db05b1c
        case WritableSpan(a, s, _) => WritableSpan(a, s + start as int, length as int)
    }

    // Slice(System.Int32): ArgumentOutOfRangeException is a precondition.
    function m_c4e3ac192c7b55bf(start: int32): e_8065e2470db05b1c<T>
        requires Valid()
        requires 0 <= start <= m_be29c176ca8e71c5()
    {
        m_d9a1e5884cefaf93(start, m_be29c176ca8e71c5() - start)
    }

    // The implicit span conversion to ReadOnlySpan<T>: a read-only span over the same array.
    function AsReadOnly(): e_3cfbd306079e2535<T>
        requires Valid()
    {
        match this
        case y_8065e2470db05b1c => y_3cfbd306079e2535
        case WritableSpan(a, start, count) => SpanOverArray(a, start, count)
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
type e_8065e2470db05b1c<T> = x: x_8065e2470db05b1c<T> | x.Valid() witness y_8065e2470db05b1c
