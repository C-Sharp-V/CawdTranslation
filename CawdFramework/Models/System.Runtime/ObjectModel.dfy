// The collections of System.Collections.ObjectModel that System.Runtime contains.

// System.Collections.ObjectModel.Collection<T>: a list whose elements are given by Elements, from the first.
trait t_dd8348db862989bc<T> extends object, i_21d5deb6da6174ae<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0): the elements are compared with the default comparer of T, which Dafny doesn't know.
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures -1 <= result as int < |Elements()|
        ensures Elements() == old(Elements())

    // Insert(System.Int32,`0).
    method m_88474373f26e0a93(index: int32, item: T)
        requires 0 <= index as int <= |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + [item] + old(Elements())[index..]

    // Remove(`0): the elements are compared with the default comparer of T, which Dafny doesn't know.
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // set_Item(System.Int32,`0).
    method m_3b151d9fa2a2746e(index: int32, value: T)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := value]
}

class c_dd8348db862989bc<T> extends t_dd8348db862989bc<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_f2ecc8cad85d9565()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Generic.IList{`0}).
    constructor {:axiom} n_685d05a1d71f759e(list: i_dd3f7ab902c74d76<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures -1 <= result as int < |Elements()|
        ensures Elements() == old(Elements())

    method {:axiom} m_88474373f26e0a93(index: int32, item: T)
        requires 0 <= index as int <= |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + [item] + old(Elements())[index..]

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]

    method {:axiom} m_3b151d9fa2a2746e(index: int32, value: T)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := value]
}

// System.Collections.ObjectModel.ReadOnlyCollection<T>: a read-only view of a list, whose elements are given by Elements.
trait t_cb2221685904f182<T> extends object, i_21d5deb6da6174ae<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }

    // Contains(`0).
    method m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0).
    method m_fdb181ca923150f6(value: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_cb2221685904f182<T>)
        modifies (iset o: object {:nowarn} | true)
}

class c_cb2221685904f182<T> extends t_cb2221685904f182<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor(System.Collections.Generic.IList{`0}).
    constructor {:axiom} n_2637fcde2e79ca18(list: i_dd3f7ab902c74d76<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(value: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.ObjectModel.ReadOnlyDictionary<TKey, TValue>: a read-only view of a dictionary.
trait t_2608d7858afe2a8e<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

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

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_2608d7858afe2a8e<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: t_3ff1759d1644ec50<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: t_bfe7466f4a7c5e3e<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
}

class c_2608d7858afe2a8e<TKey, TValue> extends t_2608d7858afe2a8e<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor(System.Collections.Generic.IDictionary{`0,`1}).
    constructor {:axiom} n_a93db5041eb53fc7(dictionary: i_295483a888f21450<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: t_3ff1759d1644ec50<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_60c8de2f4a27db8b() returns (result: t_bfe7466f4a7c5e3e<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
}

// ReadOnlyDictionary<TKey, TValue>.KeyCollection.
trait t_3ff1759d1644ec50<TKey, TValue> extends object, i_47b64351a3ef8fb7<TKey>
{
    function Elements(): BoundedSeq<TKey>
        reads this

    // Contains(`0).
    method m_1a7a0df50e033b17(item: TKey) returns (result: bool)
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

class c_3ff1759d1644ec50<TKey, TValue> extends t_3ff1759d1644ec50<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TKey>
        reads this

    method {:axiom} m_1a7a0df50e033b17(item: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<TKey>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)
}

// ReadOnlyDictionary<TKey, TValue>.ValueCollection.
trait t_bfe7466f4a7c5e3e<TKey, TValue> extends object, i_47b64351a3ef8fb7<TValue>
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

class c_bfe7466f4a7c5e3e<TKey, TValue> extends t_bfe7466f4a7c5e3e<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<TValue>
        reads this

    method {:axiom} m_53e3eeffc7094ca4(pArray: array<TValue>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.ObjectModel.ReadOnlySet<T>: a read-only view of a set, in an order that is not specified.
trait t_9230490c63adbe95<T> extends object, i_28c15bcdd6c0baaf<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Contains(`0).
    function m_1a7a0df50e033b17(item: T): bool
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_9230490c63adbe95<T>)
        modifies (iset o: object {:nowarn} | true)
}

class c_9230490c63adbe95<T> extends t_9230490c63adbe95<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor(System.Collections.Generic.ISet{`0}).
    constructor {:axiom} n_231db1577eb155c8(pSet: i_2fe7c8560d6eae11<T>)
        modifies (iset o: object {:nowarn} | true)

    function {:axiom} m_1a7a0df50e033b17(item: T): bool
        reads this
}
