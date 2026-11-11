// System.Collections.Generic.SortedList<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in the order of the keys.
trait t_7d5bff62b1b7f7a7<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // ContainsValue(`1).
    method m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // GetKeyAtIndex(System.Int32).
    method m_3f8b79e2fa8d5957(index: int32) returns (result: TKey)
        modifies (iset o: object {:nowarn} | true)

    // GetValueAtIndex(System.Int32).
    method m_adebe81d3c3a0cfe(index: int32) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // IndexOfKey(`0).
    method m_506f1c40b3c9608c(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOfValue(`1).
    method m_48f4d5e1a450ba17(value: TValue) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    // SetValueAtIndex(System.Int32,`1).
    method m_7fbab3e4d98d8c1d(index: int32, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // TrimExcess.
    method m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Capacity.
    method m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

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

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: i_dd3f7ab902c74d76<TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Capacity(System.Int32).
    method m_a87e211aabc37878(value: int32)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

class c_7d5bff62b1b7f7a7<TKey, TValue> extends t_7d5bff62b1b7f7a7<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor.
    constructor {:axiom} n_29faea14ce1e0dcb()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Generic.IDictionary{`0,`1}).
    constructor {:axiom} n_b9ea8af20d37eecb(dictionary: i_295483a888f21450<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32).
    constructor {:axiom} n_fc1caa308a1d8f86(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3f8b79e2fa8d5957(index: int32) returns (result: TKey)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_adebe81d3c3a0cfe(index: int32) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_506f1c40b3c9608c(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_48f4d5e1a450ba17(value: TValue) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_7fbab3e4d98d8c1d(index: int32, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: i_dd3f7ab902c74d76<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_60c8de2f4a27db8b() returns (result: i_dd3f7ab902c74d76<TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a87e211aabc37878(value: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}
