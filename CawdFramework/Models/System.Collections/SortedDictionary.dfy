// System.Collections.Generic.SortedDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in the order of the keys, with its key
// and value collections.

// SortedDictionary<TKey, TValue>.
trait t_2272f2794742f9e8<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue)
        requires !m_2994eed38e6c9de4(key)
        modifies (iset o: object {:nowarn} | true)
        ensures |Elements()| == |old(Elements())| + 1
        ensures y_67719fdb14743c46(key, value) in Elements()
        ensures m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures m_1b5e29f59eacf3d3(key) == value
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this
        ensures m_2994eed38e6c9de4(key) ==> |Elements()| > 0

    // get_Item(`0): KeyNotFoundException, thrown for a key that the dictionary doesn't contain, is a precondition. The methods state the values of the keys
    // with get_Item, as they state the keys with ContainsKey (see the model of Dictionary<TKey, TValue>).
    function m_1b5e29f59eacf3d3(key: TKey): TValue
        reads this
        requires m_2994eed38e6c9de4(key)

    // ContainsValue(`1).
    method m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // CopyTo(System.Collections.Generic.KeyValuePair{`0,`1}[],System.Int32).
    method m_cb57159971c1909e(pArray: array<x_67719fdb14743c46<TKey, TValue>>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_2994eed38e6c9de4(key))
        ensures !m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> p_c29cd1d137eec144 == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: t_c0009323185e5d4f<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: t_d892be700974c0d7<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures m_2994eed38e6c9de4(key)
        ensures |Elements()| == |old(Elements())| + (if old(m_2994eed38e6c9de4(key)) then 0 else 1)
        ensures !old(m_2994eed38e6c9de4(key)) ==> y_67719fdb14743c46(key, value) in Elements()
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures m_1b5e29f59eacf3d3(key) == value
        ensures !old(m_2994eed38e6c9de4(key)) ==> forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))
}

class c_2272f2794742f9e8<TKey, TValue> extends t_2272f2794742f9e8<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor.
    constructor {:axiom} n_f1952e16027a3cc6()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    // #ctor(System.Collections.Generic.IDictionary{`0,`1}).
    constructor {:axiom} n_2fedc6639d045ed4(dictionary: i_295483a888f21450<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_db41e5999db124bc(key: TKey, value: TValue)
        requires !m_2994eed38e6c9de4(key)
        modifies (iset o: object {:nowarn} | true)
        ensures |Elements()| == |old(Elements())| + 1
        ensures y_67719fdb14743c46(key, value) in Elements()
        ensures m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures m_1b5e29f59eacf3d3(key) == value
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this
        ensures m_2994eed38e6c9de4(key) ==> |Elements()| > 0

    function {:axiom} m_1b5e29f59eacf3d3(key: TKey): TValue
        reads this
        requires m_2994eed38e6c9de4(key)

    method {:axiom} m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_cb57159971c1909e(pArray: array<x_67719fdb14743c46<TKey, TValue>>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_2994eed38e6c9de4(key))
        ensures !m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> value == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: t_c0009323185e5d4f<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_60c8de2f4a27db8b() returns (result: t_d892be700974c0d7<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures m_2994eed38e6c9de4(key)
        ensures |Elements()| == |old(Elements())| + (if old(m_2994eed38e6c9de4(key)) then 0 else 1)
        ensures !old(m_2994eed38e6c9de4(key)) ==> y_67719fdb14743c46(key, value) in Elements()
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures m_1b5e29f59eacf3d3(key) == value
        ensures !old(m_2994eed38e6c9de4(key)) ==> forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))
}

// SortedDictionary<TKey, TValue>.KeyCollection: the keys, in order.
trait t_c0009323185e5d4f<TKey, TValue> extends object, i_47b64351a3ef8fb7<TKey>
{
    function Elements(): BoundedSeq<TKey>
        reads this

    // Contains(`0).
    method m_1a7a0df50e033b17(item: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<TKey>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_c0009323185e5d4f<TKey, TValue> extends t_c0009323185e5d4f<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TKey>
        reads this

    // #ctor(System.Collections.Generic.SortedDictionary{`0,`1}).
    constructor {:axiom} n_492727e3d7f909c0(dictionary: t_2272f2794742f9e8<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a7a0df50e033b17(item: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<TKey>, index: int32)
        modifies (iset o: object {:nowarn} | true)
}

// SortedDictionary<TKey, TValue>.ValueCollection: the values, in the order of their keys.
trait t_d892be700974c0d7<TKey, TValue> extends object, i_47b64351a3ef8fb7<TValue>
{
    function Elements(): BoundedSeq<TValue>
        reads this

    // CopyTo(`1[],System.Int32).
    method m_53e3eeffc7094ca4(pArray: array<TValue>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_d892be700974c0d7<TKey, TValue> extends t_d892be700974c0d7<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TValue>
        reads this

    // #ctor(System.Collections.Generic.SortedDictionary{`0,`1}).
    constructor {:axiom} n_f3bf7e0d0f59df35(dictionary: t_2272f2794742f9e8<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_53e3eeffc7094ca4(pArray: array<TValue>, index: int32)
        modifies (iset o: object {:nowarn} | true)
}
