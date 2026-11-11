// System.Collections.Generic.OrderedDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in the order of insertion, with its key
// and value collections.

// OrderedDictionary<TKey, TValue>.
trait t_8c131a953861a700<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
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

    // EnsureCapacity(System.Int32).
    method m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // GetAt(System.Int32).
    method m_ae7ab4ecb11f69cc(index: int32) returns (result: x_67719fdb14743c46<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0).
    method m_fdb181ca923150f6(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Insert(System.Int32,`0,`1).
    method m_2777b9b42d77e611(index: int32, key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0,`1@).
    method m_08b0abc7d4d27e91(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    // SetAt(System.Int32,`0,`1).
    method m_f0d7a5312339eaf9(index: int32, key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // SetAt(System.Int32,`1).
    method m_c5defc0f1fa72a1b(index: int32, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // TrimExcess.
    method m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    // TrimExcess(System.Int32).
    method m_d17c7f1e3080d259(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,`1).
    method m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,`1,System.Int32@).
    method m_634ad890b611af9a(key: TKey, value: TValue) returns (result: bool, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@,System.Int32@).
    method m_c656d455009cb368(key: TKey) returns (result: bool, value: TValue, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Capacity.
    method m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Comparer.
    method m_19d2a1ba3398538f() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: t_6b3e2131ca4ebca7<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: t_6c99ea0828b68f55<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

class c_8c131a953861a700<TKey, TValue> extends t_8c131a953861a700<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor.
    constructor {:axiom} n_fb133794e71fe297()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Generic.IDictionary{`0,`1}).
    constructor {:axiom} n_44f761b5fb39bd6b(dictionary: i_295483a888f21450<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Collections.Generic.IDictionary{`0,`1},System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_bdb826ea12a68593(dictionary: i_295483a888f21450<TKey, TValue>, comparer: i_18ece496a0fa9a15?<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_cddaab66767934f1(comparer: i_18ece496a0fa9a15?<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32).
    constructor {:axiom} n_bcb7c04068284670(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_b365eaef1456c728(capacity: int32, comparer: i_18ece496a0fa9a15?<TKey>)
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

    method {:axiom} m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ae7ab4ecb11f69cc(index: int32) returns (result: x_67719fdb14743c46<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(key: TKey) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2777b9b42d77e611(index: int32, key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_08b0abc7d4d27e91(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_f0d7a5312339eaf9(index: int32, key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c5defc0f1fa72a1b(index: int32, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d17c7f1e3080d259(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_634ad890b611af9a(key: TKey, value: TValue) returns (result: bool, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c656d455009cb368(key: TKey) returns (result: bool, value: TValue, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_19d2a1ba3398538f() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: t_6b3e2131ca4ebca7<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_60c8de2f4a27db8b() returns (result: t_6c99ea0828b68f55<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

// OrderedDictionary<TKey, TValue>.KeyCollection: the keys, in order.
trait t_6b3e2131ca4ebca7<TKey, TValue> extends object, i_47b64351a3ef8fb7<TKey>
{
    function Elements(): BoundedSeq<TKey>
        reads this

    // Contains(`0).
    method m_1a7a0df50e033b17(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<TKey>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_6b3e2131ca4ebca7<TKey, TValue> extends t_6b3e2131ca4ebca7<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TKey>
        reads this

    method {:axiom} m_1a7a0df50e033b17(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<TKey>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)
}

// OrderedDictionary<TKey, TValue>.ValueCollection: the values, in the order of their keys.
trait t_6c99ea0828b68f55<TKey, TValue> extends object, i_47b64351a3ef8fb7<TValue>
{
    function Elements(): BoundedSeq<TValue>
        reads this

    // CopyTo(`1[],System.Int32).
    method m_53e3eeffc7094ca4(pArray: array<TValue>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_6c99ea0828b68f55<TKey, TValue> extends t_6c99ea0828b68f55<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TValue>
        reads this

    method {:axiom} m_53e3eeffc7094ca4(pArray: array<TValue>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)
}
