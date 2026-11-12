// The read-only collection interfaces of System.Collections.Generic. A collection of the framework declares one family of interfaces only, the read-only
// one, since a method of the translation library has only one root method (see the Identifiers section of its specification). Their functions have no
// body: a postcondition ties them to Elements, and the collections that implement them give them a body.

// System.Collections.Generic.IReadOnlyCollection<T>: a collection whose elements are given by Elements.
trait i_47b64351a3ef8fb7<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
}

// System.Collections.Generic.IReadOnlyList<T>: ArgumentOutOfRangeException, thrown for an index out of range, is a precondition.
trait i_21d5deb6da6174ae<T> extends object, i_47b64351a3ef8fb7<T>
{
    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
}

// System.Collections.Generic.IReadOnlySet<T>: a collection whose elements are given by Elements, in an order that is not specified.
trait i_28c15bcdd6c0baaf<T> extends object, i_47b64351a3ef8fb7<T>
{
    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
}

// System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified.
// Its functions and methods have no requires or ensures clause: each class that implements it, such as Dictionary<TKey, TValue>, states its own.
trait i_eba4d1fc94287c79<TKey, TValue> extends object, i_47b64351a3ef8fb7<x_67719fdb14743c46<TKey, TValue>>
{
    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // TryGetValue(`0,`1@): the out parameter is a return value of the method.
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}
