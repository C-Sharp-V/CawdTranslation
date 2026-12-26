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

    // Contains(`0): NullReferenceException, thrown for the default value, is a precondition. The elements are compared with EqualityComparer<T>.Default,
    // which is not known to Dafny, so the result is only specified for an empty array.
    function {:axiom} m_1a7a0df50e033b17(item: T): bool
        requires ImmutableArrayOf?
        ensures |Elements()| == 0 ==> !m_1a7a0df50e033b17(item)

    // get_IsEmpty: NullReferenceException, thrown for the default value, is a precondition.
    function m_73ef0feffe790246(): bool
        requires ImmutableArrayOf?
    {
        |Elements()| == 0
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

    // AddRange(System.Collections.Immutable.ImmutableArray{`0}): an array with the items after the elements. NullReferenceException, for a default value,
    // is a precondition on both arrays. The bound on the length of the result is an axiom, as for Add.
    function {:axiom} m_c5701afb1967ccd0(items: x_8c38be41520c07df<T>): x_8c38be41520c07df<T>
        requires ImmutableArrayOf?
        requires items.ImmutableArrayOf?
        ensures m_c5701afb1967ccd0(items).ImmutableArrayOf?
        ensures m_c5701afb1967ccd0(items).Elements() == Elements() + items.Elements()

    // RemoveAt(System.Int32): an array without the element at the index. ArgumentOutOfRangeException is a precondition.
    function m_e9556fa17c7b979d(index: int32): x_8c38be41520c07df<T>
        requires ImmutableArrayOf?
        requires 0 <= index as int < |Elements()|
        ensures m_e9556fa17c7b979d(index).ImmutableArrayOf?
    {
        ImmutableArrayOf(Elements()[..index] + Elements()[index + 1..])
    }

    // The conversion to IReadOnlyList<T>, which creates an object in C# (see the Collection Structure Conversions section of the translation library
    // specification). C# throws InvalidOperationException when the conversion of the default value is used, so it is a precondition here. The method doesn't
    // state that the result is a new object: C# compares two conversions of the same array as different with ==, but as equal with Equals.
    static method ToReadOnlyList(items: x_8c38be41520c07df<T>) returns (result: i_21d5deb6da6174ae<T>)
        requires items.ImmutableArrayOf?
        ensures result.Elements() == items.Elements()
    {
        result := new ImmutableArrayBox(items);
    }
}

// The object that C# creates for the conversion of an ImmutableArray<T> to IReadOnlyList<T>. Its elements never change.
class ImmutableArrayBox<T> extends object, i_21d5deb6da6174ae<T>
{
    const Items: BoundedSeq<T>

    constructor(items: x_8c38be41520c07df<T>)
        requires items.ImmutableArrayOf?
        ensures Elements() == items.Elements()
    {
        Items := items.Elements();
    }

    function Elements(): BoundedSeq<T>
        reads this
    {
        Items
    }

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }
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
