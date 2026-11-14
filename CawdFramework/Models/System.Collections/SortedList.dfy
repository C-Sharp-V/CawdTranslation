// System.Collections.Generic.SortedList<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in the order of the keys.
trait t_7d5bff62b1b7f7a7<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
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

    // GetKeyAtIndex(System.Int32).
    method m_3f8b79e2fa8d5957(index: int32) returns (result: TKey)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[index].PairKey
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // GetValueAtIndex(System.Int32).
    method m_adebe81d3c3a0cfe(index: int32) returns (result: TValue)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[index].PairValue
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // IndexOfKey(`0).
    method m_506f1c40b3c9608c(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|
        ensures (result >= 0) == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // IndexOfValue(`1).
    method m_48f4d5e1a450ba17(value: TValue) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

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

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // SetValueAtIndex(System.Int32,`1).
    method m_7fbab3e4d98d8c1d(index: int32, value: TValue)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := y_67719fdb14743c46(old(Elements())[index].PairKey, value)]
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))

    // TrimExcess.
    method m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> p_c29cd1d137eec144 == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Capacity.
    method m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result as int >= |Elements()|
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: i_dd3f7ab902c74d76<TKey>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: i_dd3f7ab902c74d76<TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // set_Capacity(System.Int32).
    method m_a87e211aabc37878(value: int32)
        requires |Elements()| <= value as int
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

class c_7d5bff62b1b7f7a7<TKey, TValue> extends t_7d5bff62b1b7f7a7<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor.
    constructor {:axiom} n_29faea14ce1e0dcb()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    // #ctor(System.Collections.Generic.IDictionary{`0,`1}).
    constructor {:axiom} n_b9ea8af20d37eecb(dictionary: i_295483a888f21450<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32).
    constructor {:axiom} n_fc1caa308a1d8f86(capacity: int32)
        requires 0 <= capacity
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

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

    method {:axiom} m_3f8b79e2fa8d5957(index: int32) returns (result: TKey)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[index].PairKey
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_adebe81d3c3a0cfe(index: int32) returns (result: TValue)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[index].PairValue
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_506f1c40b3c9608c(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|
        ensures (result >= 0) == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_48f4d5e1a450ba17(value: TValue) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_2994eed38e6c9de4(key))
        ensures !m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_7fbab3e4d98d8c1d(index: int32, value: TValue)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := y_67719fdb14743c46(old(Elements())[index].PairKey, value)]
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == m_2994eed38e6c9de4(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> value == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result as int >= |Elements()|
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: i_dd3f7ab902c74d76<TKey>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_60c8de2f4a27db8b() returns (result: i_dd3f7ab902c74d76<TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_a87e211aabc37878(value: int32)
        requires |Elements()| <= value as int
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
