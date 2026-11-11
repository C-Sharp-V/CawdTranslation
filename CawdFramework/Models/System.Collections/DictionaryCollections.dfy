// The key and value collections of System.Collections.Generic.Dictionary<TKey, TValue>, in the order of the elements of the dictionary.

// Dictionary<TKey, TValue>.KeyCollection.
trait t_cc8cc62908c7e5ad<TKey, TValue> extends object, i_47b64351a3ef8fb7<TKey>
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

class c_cc8cc62908c7e5ad<TKey, TValue> extends t_cc8cc62908c7e5ad<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TKey>
        reads this

    // #ctor(System.Collections.Generic.Dictionary{`0,`1}).
    constructor {:axiom} n_33ddb3940ec1b21c(dictionary: t_9019d2c5d6990e80<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a7a0df50e033b17(item: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<TKey>, index: int32)
        modifies (iset o: object {:nowarn} | true)
}

// Dictionary<TKey, TValue>.ValueCollection.
trait t_9c60bcb87f3aa395<TKey, TValue> extends object, i_47b64351a3ef8fb7<TValue>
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

class c_9c60bcb87f3aa395<TKey, TValue> extends t_9c60bcb87f3aa395<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TValue>
        reads this

    // #ctor(System.Collections.Generic.Dictionary{`0,`1}).
    constructor {:axiom} n_eea4a970412f0d17(dictionary: t_9019d2c5d6990e80<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_53e3eeffc7094ca4(pArray: array<TValue>, index: int32)
        modifies (iset o: object {:nowarn} | true)
}
