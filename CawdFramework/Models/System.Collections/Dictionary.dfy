// System.Collections.Generic.Dictionary<TKey, TValue>: a derivable collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified.
// As a derivable class, it has no fields, and a class that derives from it redeclares its functions and methods without body with their clauses, which the
// builder copies to the manifest (see the Derivable Classes section of the framework specification).
// The keys are compared with the comparer of the dictionary, which Dafny doesn't know: the clauses state which keys the dictionary contains with ContainsKey,
// never with the equality of Dafny, except for the pair of a key that a method adds, which holds that key.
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

    // ContainsKey(`0): a key that the dictionary contains is equal, for its comparer, to the key of one of its elements.
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this
        ensures m_2994eed38e6c9de4(key) ==> |Elements()| > 0

    // get_Item(`0): KeyNotFoundException, thrown for a key that the dictionary doesn't contain, is a precondition. The methods state the values of the keys
    // with get_Item, as they state the keys with ContainsKey: the value of a key that a method doesn't change is kept.
    function m_1b5e29f59eacf3d3(key: TKey): TValue
        reads this
        requires m_2994eed38e6c9de4(key)

    // Add(`0,`1): ArgumentException, thrown for a key already in the dictionary, is a precondition.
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

    // Remove(`0): another key equal to the key for the comparer is removed too, so the other keys are not known to remain.
    method m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_2994eed38e6c9de4(key))
        ensures !m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // TryAdd(`0,`1).
    method m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == !old(m_2994eed38e6c9de4(key))
        ensures m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| + 1 && y_67719fdb14743c46(key, value) in Elements()
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> m_1b5e29f59eacf3d3(key) == value
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // TryGetValue(`0,`1@): the out parameter is a return value of the method.
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures result == m_2994eed38e6c9de4(key)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> value == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: t_cc8cc62908c7e5ad<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: t_9c60bcb87f3aa395<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    // set_Item(`0,`1): the value of a key already in the dictionary is replaced, and the key it holds is kept.
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures m_2994eed38e6c9de4(key)
        ensures |Elements()| == |old(Elements())| + (if old(m_2994eed38e6c9de4(key)) then 0 else 1)
        ensures !old(m_2994eed38e6c9de4(key)) ==> y_67719fdb14743c46(key, value) in Elements()
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures m_1b5e29f59eacf3d3(key) == value
        ensures !old(m_2994eed38e6c9de4(key)) ==> forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))
}

class c_9019d2c5d6990e80<TKey, TValue> extends t_9019d2c5d6990e80<TKey, TValue>
{
    // #ctor.
    constructor {:axiom} n_d2714aab90432feb()
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    // #ctor(System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_e9788a61edc29539(comparer: i_18ece496a0fa9a15?<TKey>)
        ensures Elements() == []
        ensures forall k: TKey :: !m_2994eed38e6c9de4(k)

    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this
        ensures m_2994eed38e6c9de4(key) ==> |Elements()| > 0

    function {:axiom} m_1b5e29f59eacf3d3(key: TKey): TValue
        reads this
        requires m_2994eed38e6c9de4(key)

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

    method {:axiom} m_a0e61044cdf27576(key: TKey) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_2994eed38e6c9de4(key))
        ensures !m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> old(m_2994eed38e6c9de4(k)))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == !old(m_2994eed38e6c9de4(key))
        ensures m_2994eed38e6c9de4(key)
        ensures result ==> |Elements()| == |old(Elements())| + 1 && y_67719fdb14743c46(key, value) in Elements()
        ensures !result ==> Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_2994eed38e6c9de4(k))
        ensures !result ==> forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> m_1b5e29f59eacf3d3(key) == value
        ensures forall k: TKey :: old(allocated(k)) ==> (old(m_2994eed38e6c9de4(k)) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)
        ensures result == m_2994eed38e6c9de4(key)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures result ==> value == m_1b5e29f59eacf3d3(key)
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: t_cc8cc62908c7e5ad<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) == old(m_2994eed38e6c9de4(k)))
        ensures forall k: TKey :: old(allocated(k)) ==> (m_2994eed38e6c9de4(k) ==> m_1b5e29f59eacf3d3(k) == old(m_1b5e29f59eacf3d3(k)))

    method {:axiom} m_60c8de2f4a27db8b() returns (result: t_9c60bcb87f3aa395<TKey, TValue>)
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
