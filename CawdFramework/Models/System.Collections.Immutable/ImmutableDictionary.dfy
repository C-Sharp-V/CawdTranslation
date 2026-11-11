// System.Collections.Immutable.ImmutableDictionary<TKey, TValue> and its builder, collections of KeyValuePair<TKey, TValue> elements in an order that is
// not specified.

// ImmutableDictionary<TKey, TValue>.
trait t_9519567c52a1e9fd<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_767b2fc17b0f54af(pair: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // ContainsValue(`1).
    method m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // SetItem(`0,`1).
    method m_106ab2ada9d497c0(key: TKey, value: TValue) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // ToBuilder.
    method m_afccccfa121fc2ca() returns (result: t_19781738d6c8c40c<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetKey(`0,`0@).
    method m_ebe7331f9e82ad1d(equalKey: TKey) returns (result: bool, actualKey: TKey)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)

    // WithComparers(System.Collections.Generic.IEqualityComparer{`0}).
    method m_9c93e72f574b0998(keyComparer: i_18ece496a0fa9a15?<TKey>) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // WithComparers(System.Collections.Generic.IEqualityComparer{`0},System.Collections.Generic.IEqualityComparer{`1}).
    method m_24de84e87c066f99(keyComparer: i_18ece496a0fa9a15?<TKey>, valueComparer: i_18ece496a0fa9a15?<TValue>) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // get_KeyComparer.
    method m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // get_ValueComparer.
    method m_a9982fd55e710f08() returns (result: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)
}

class c_9519567c52a1e9fd<TKey, TValue> extends t_9519567c52a1e9fd<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    method {:axiom} m_db41e5999db124bc(key: TKey, value: TValue) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_767b2fc17b0f54af(pair: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_106ab2ada9d497c0(key: TKey, value: TValue) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_afccccfa121fc2ca() returns (result: t_19781738d6c8c40c<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ebe7331f9e82ad1d(equalKey: TKey) returns (result: bool, actualKey: TKey)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_9c93e72f574b0998(keyComparer: i_18ece496a0fa9a15?<TKey>) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_24de84e87c066f99(keyComparer: i_18ece496a0fa9a15?<TKey>, valueComparer: i_18ece496a0fa9a15?<TValue>) returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a9982fd55e710f08() returns (result: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)
}

// ImmutableDictionary<TKey, TValue>.Builder.
trait t_19781738d6c8c40c<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_00a955b969ce6a16(item: x_67719fdb14743c46<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_767b2fc17b0f54af(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // ContainsValue(`1).
    method m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // GetValueOrDefault(`0,`1).
    method m_39e5ac904ad8461d(key: TKey, defaultValue: TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Remove(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_8c7767e4dcb8ea70(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ToImmutable.
    method m_d256d00e9601d83a() returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetKey(`0,`0@).
    method m_ebe7331f9e82ad1d(equalKey: TKey) returns (result: bool, actualKey: TKey)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_KeyComparer.
    method m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // get_ValueComparer.
    method m_a9982fd55e710f08() returns (result: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // set_KeyComparer(System.Collections.Generic.IEqualityComparer{`0}).
    method m_5a9e91ad6e79d658(value: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // set_ValueComparer(System.Collections.Generic.IEqualityComparer{`1}).
    method m_18aa7de89625456b(value: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)
}

class c_19781738d6c8c40c<TKey, TValue> extends t_19781738d6c8c40c<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    method {:axiom} m_00a955b969ce6a16(item: x_67719fdb14743c46<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_767b2fc17b0f54af(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_205c2828647303e4(value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_39e5ac904ad8461d(key: TKey, defaultValue: TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_8c7767e4dcb8ea70(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d256d00e9601d83a() returns (result: t_9519567c52a1e9fd<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ebe7331f9e82ad1d(equalKey: TKey) returns (result: bool, actualKey: TKey)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a9982fd55e710f08() returns (result: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5a9e91ad6e79d658(value: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_18aa7de89625456b(value: i_18ece496a0fa9a15<TValue>)
        modifies (iset o: object {:nowarn} | true)
}
