// The groupings of System.Linq, which GroupBy and ToLookup create. These LINQ methods are not supported, but the types can be used as values.

// System.Linq.IGrouping<TKey, TElement>: the elements of a group, with their key.
trait i_9a6776c0e0992c10<TKey, TElement> extends object
{
    function Elements(): BoundedSeq<TElement>
        reads this

    // get_Key.
    method m_13a89a8f2e310d66() returns (result: TKey)
        modifies (iset o: object {:nowarn} | true)
}

// System.Linq.ILookup<TKey, TElement>: a collection of groupings.
trait i_9d0bbbcd3e2e97fb<TKey, TElement> extends object
{
    function Elements(): BoundedSeq<i_9a6776c0e0992c10<TKey, TElement>>
        reads this

    // Contains(`0).
    method m_1a7a0df50e033b17(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
}

// System.Linq.Lookup<TKey, TElement>.
trait t_a5bc7c2f4b9f6d24<TKey, TElement> extends object, i_9d0bbbcd3e2e97fb<TKey, TElement>
{
    function Elements(): BoundedSeq<i_9a6776c0e0992c10<TKey, TElement>>
        reads this

    // Contains(`0).
    method m_1a7a0df50e033b17(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_a5bc7c2f4b9f6d24<TKey, TElement> extends t_a5bc7c2f4b9f6d24<TKey, TElement>
{
    function {:axiom} Elements(): BoundedSeq<i_9a6776c0e0992c10<TKey, TElement>>
        reads this

    method {:axiom} m_1a7a0df50e033b17(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
}
