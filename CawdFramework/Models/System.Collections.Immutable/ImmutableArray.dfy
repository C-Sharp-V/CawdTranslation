// System.Collections.Immutable.ImmutableArray<T>: a readonly structure that is a collection, whose Elements function reads no mutable state. Its default
// value, y_8c38be41520c07df, has IsDefault true, and is not equal to the result of FromElements([]). C# throws NullReferenceException when the default value is
// enumerated or its length is read, so Elements, get_Length and get_Item have the precondition that the value is not the default value.
datatype x_8c38be41520c07df<T> = y_8c38be41520c07df | ImmutableArrayOf(Items: seq<T>)
{
    // The array with these elements, in order, for collection expressions (see the Spread Elements section of the translation library specification).
    static function FromElements(items: seq<T>): x_8c38be41520c07df<T>
        ensures FromElements(items).ImmutableArrayOf?
    {
        ImmutableArrayOf(items)
    }

    // The bound on the number of elements is an axiom, as for the other collections.
    function {:axiom} Elements(): BoundedSeq<T>
        requires ImmutableArrayOf?
        ensures Elements() == Items

    // get_IsDefault.
    function m_bc32b881cc7e78b8(): bool
    {
        y_8c38be41520c07df?
    }

    // get_Length.
    function m_be29c176ca8e71c5(): int32
        requires ImmutableArrayOf?
    {
        |Elements()| as int32
    }

    // get_Item(System.Int32): IndexOutOfRangeException is a precondition.
    function m_6e1a0409b6d2f3f1(index: int32): T
        requires ImmutableArrayOf?
        requires 0 <= index as int < |Elements()|
    {
        Elements()[index]
    }

    // AsSpan: the span over the elements, which never change.
    function m_739ba42e9cf82edc(): e_3cfbd306079e2535<T>
        requires ImmutableArrayOf?
    {
        x_3cfbd306079e2535<T>.FromElements(Elements())
    }

    // SetItem(System.Int32,`0): an array with the item at the index. ArgumentOutOfRangeException is a precondition.
    function m_bcb549d61a330ebb(index: int32, item: T): x_8c38be41520c07df<T>
        requires ImmutableArrayOf?
        requires 0 <= index as int < |Elements()|
        ensures m_bcb549d61a330ebb(index, item).ImmutableArrayOf?
    {
        ImmutableArrayOf(Elements()[index := item])
    }

    // Add(`0): an array with the item after the elements. As for Concat, a result too long for an array is an exit with an exception in C#, so the bound
    // on its length is an axiom.
    function {:axiom} m_173b62318bdbb4ec(item: T): x_8c38be41520c07df<T>
        requires ImmutableArrayOf?
        ensures m_173b62318bdbb4ec(item).ImmutableArrayOf?
        ensures m_173b62318bdbb4ec(item).Elements() == Elements() + [item]
}

// System.Collections.Immutable.ImmutableArray<T>.Builder: a collection, created by ImmutableArray.CreateBuilder<T>.
trait t_568e200f6555e419<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): int32
        reads this
    {
        |Elements()| as int32
    }

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    // ToImmutable: an array with the elements of the builder, which is not the default value.
    method m_d256d00e9601d83a() returns (result: x_8c38be41520c07df<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result.ImmutableArrayOf? && result.Elements() == Elements()
}
