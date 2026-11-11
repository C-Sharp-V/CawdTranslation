// The mutable collection interfaces of System.Collections.Generic. The collections of the framework declare the read-only interfaces instead (see
// ReadOnlyCollections.dfy), so that these are only used as the types of values.

// System.Collections.Generic.ICollection<T>: a collection whose elements are given by Elements.
trait i_b03a45866e2b667c<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|

    // get_IsReadOnly.
    method m_09b0a5e1bc7171e6() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Generic.IList<T>: ArgumentOutOfRangeException, thrown for an index out of range, is a precondition of get_Item.
trait i_dd3f7ab902c74d76<T> extends object, i_b03a45866e2b667c<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]

    // IndexOf(`0).
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Insert(System.Int32,`0).
    method m_88474373f26e0a93(index: int32, item: T)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(System.Int32,`0).
    method m_3b151d9fa2a2746e(index: int32, value: T)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Generic.IDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified. Its
// Remove(`0) is not declared: it has the signature of ICollection<KeyValuePair<TKey, TValue>>.Remove(`0), which is another method.
trait i_295483a888f21450<TKey, TValue> extends object, i_b03a45866e2b667c<x_67719fdb14743c46<TKey, TValue>>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: i_b03a45866e2b667c<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: i_b03a45866e2b667c<TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Generic.ISet<T>: a collection whose elements are given by Elements, in an order that is not specified. Its Add(`0) is not
// declared: it has the signature of ICollection<T>.Add(`0), which is another method.
trait i_2fe7c8560d6eae11<T> extends object, i_b03a45866e2b667c<T>
{
    function Elements(): BoundedSeq<T>
        reads this
}
