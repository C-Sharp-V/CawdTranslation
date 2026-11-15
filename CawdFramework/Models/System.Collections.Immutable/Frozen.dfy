// The frozen collections of System.Collections.Frozen: abstract classes, declared as traits without class. Their instances are created by the extension
// methods of FrozenSet and FrozenDictionary, which take an IEnumerable<T> and are not declared, or are the Empty instances.

// System.Collections.Frozen.FrozenSet<T>: a collection whose elements are given by Elements, in an order that is not specified.
trait t_d1eeed278ad31e10<T> extends object, i_28c15bcdd6c0baaf<T>
{
    // The elements: a frozen set never changes, so they read no mutable state, with a decreases clause below that of the function they override.
    function Elements(): BoundedSeq<T>
        decreases {} as set<object>

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // Contains(`0): a frozen set never changes, so it reads no mutable state, and can be used in a lambda. The comparer is not known to Dafny. The
    // decreases clause stays below that of IReadOnlySet<T>.Contains, which reads the set.
    function m_1a7a0df50e033b17(item: T): bool
        decreases {} as set<object>

    // get_Empty: a framework function that reads no mutable state, since the set never changes.
    static function {:axiom} m_1a29d671420f2c4b(): t_d1eeed278ad31e10<T>
        ensures m_1a29d671420f2c4b().Elements() == []
}

// System.Collections.Frozen.FrozenDictionary<TKey, TValue>: a collection of KeyValuePair<TKey, TValue> elements, in an order that is not specified.
trait t_93e7612d35f0f76f<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    // The elements: a frozen dictionary never changes, so they read no mutable state, as for FrozenSet<T>.
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        decreases {} as set<object>

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // ContainsKey(`0): a frozen dictionary never changes, so it reads no mutable state, as Contains of FrozenSet<T>.
    function m_2994eed38e6c9de4(key: TKey): bool
        decreases {} as set<object>

    // TryGetValue(`0,`1@): the out parameter is a return value of the method.
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // get_Empty: a framework function that reads no mutable state, since the dictionary never changes.
    static function {:axiom} m_1a29d671420f2c4b(): t_93e7612d35f0f76f<TKey, TValue>
        ensures m_1a29d671420f2c4b().Elements() == []
}

// The frozen dictionary of ToFrozenDictionary, with the keys and the values selected from the elements of its source, in order (see the Frozen Collections
// section of the translation library specification). ArgumentException, thrown when the comparer finds two equal keys, is an exception exit rather than a
// precondition, since the comparer is not known to Dafny. On success, the dictionary has one element for each key, and contains each of them.
method {:axiom} FrozenDictionaryOf<TKey, TValue>(keys: seq<TKey>, values: seq<TValue>) returns (result: Outcome<t_93e7612d35f0f76f<TKey, TValue>>)
    requires |keys| == |values|
    ensures result.Normal? ==> fresh(result.value) && |result.value.Elements()| == |keys|
    ensures result.Normal? ==> forall i :: 0 <= i < |keys| ==> result.value.m_2994eed38e6c9de4(keys[i])
    ensures result.Thrown? ==> |keys| > 1

// The frozen set of ToFrozenSet, with the elements of its source, of which the comparer, not known to Dafny, keeps one of those it finds equal.
method {:axiom} FrozenSetOf<T>(items: seq<T>) returns (result: t_d1eeed278ad31e10<T>)
    ensures fresh(result) && |result.Elements()| <= |items|
    ensures |items| > 0 ==> |result.Elements()| > 0
    ensures forall i :: 0 <= i < |items| ==> result.m_1a7a0df50e033b17(items[i])
