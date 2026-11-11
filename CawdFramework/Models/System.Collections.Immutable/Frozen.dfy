// The frozen collections of System.Collections.Frozen: abstract classes, declared as traits without class. Their instances are created by the extension
// methods of FrozenSet and FrozenDictionary, which take an IEnumerable<T> and are not declared, or are the Empty instances.

// System.Collections.Frozen.FrozenSet<T>: a collection whose elements are given by Elements, in an order that is not specified.
trait t_d1eeed278ad31e10<T> extends object, i_28c15bcdd6c0baaf<T>
{
    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_d1eeed278ad31e10<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == []
}

// System.Collections.Frozen.FrozenDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified.
trait t_93e7612d35f0f76f<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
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

    // TryGetValue(`0,`1@): the out parameter is a return value of the method.
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_93e7612d35f0f76f<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == []
}
