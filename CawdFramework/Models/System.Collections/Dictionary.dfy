// System.Collections.Generic.Dictionary<TKey, TValue>: a derivable collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified.
// As a derivable class, it has no fields, and its functions and methods without body have no requires or ensures clause, so that the redeclarations in
// the classes that derive from it match them (see the Derivable Classes section of the framework specification).
trait t_9019d2c5d6990e80<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // Add(`0,`1): ArgumentException, thrown for a key already in the dictionary, is not represented, since a generated declaration has no precondition.
    method m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,`1).
    method m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@): the out parameter is a return value of the method.
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: t_cc8cc62908c7e5ad<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: t_9c60bcb87f3aa395<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

class c_9019d2c5d6990e80<TKey, TValue> extends t_9019d2c5d6990e80<TKey, TValue>
{
    // #ctor.
    constructor {:axiom} n_d2714aab90432feb()
        ensures Elements() == []

    // #ctor(System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_e9788a61edc29539(comparer: i_18ece496a0fa9a15?<TKey>)
        ensures Elements() == []

    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_db41e5999db124bc(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: t_cc8cc62908c7e5ad<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_60c8de2f4a27db8b() returns (result: t_9c60bcb87f3aa395<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}
