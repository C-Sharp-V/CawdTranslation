// The concurrent collections of System.Collections.Concurrent. Elements is a snapshot of the elements: another thread can change them between two
// calls, which the frame of the methods, that can modify any object, allows.

// System.Collections.Concurrent.IProducerConsumerCollection<T>.
trait i_2737c23f05a8dce8<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0).
    method m_c2a3085051d38a19(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryTake(`0@).
    method m_6ef2e38f7d6c39cb() returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Concurrent.ConcurrentDictionary<TKey, TValue>: KeyValuePair<TKey, TValue> elements, in an order that is not specified.
trait t_0774679efa2710ee<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // AddOrUpdate(`0,System.Func{`0,`1},System.Func{`0,`1,`1}).
    method m_b80af02d163e3016(key: TKey, addValueFactory: TKey -> TValue, updateValueFactory: (TKey, TValue) -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // AddOrUpdate(`0,`1,System.Func{`0,`1,`1}).
    method m_7706d132060d1b26(key: TKey, addValue: TValue, updateValueFactory: (TKey, TValue) -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // AddOrUpdate``1(`0,System.Func{`0,``0,`1},System.Func{`0,`1,``0,`1},``0).
    method m_b5eb4b595672892c<g_932f98d23b146d84>(key: TKey, addValueFactory: (TKey, g_932f98d23b146d84) -> TValue, updateValueFactory: (TKey, TValue, g_932f98d23b146d84) -> TValue, factoryArgument: g_932f98d23b146d84) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // ContainsKey(`0).
    function m_2994eed38e6c9de4(key: TKey): bool
        reads this

    // GetOrAdd(`0,System.Func{`0,`1}).
    method m_0ba53fc7946caed8(key: TKey, valueFactory: TKey -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // GetOrAdd(`0,`1).
    method m_5146f8641422cfd0(key: TKey, value: TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // GetOrAdd``1(`0,System.Func{`0,``0,`1},``0).
    method m_06577458b3451914<g_dd4fd1e743c20a9e>(key: TKey, valueFactory: (TKey, g_dd4fd1e743c20a9e) -> TValue, factoryArgument: g_dd4fd1e743c20a9e) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<x_67719fdb14743c46<TKey, TValue>>)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,`1).
    method m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, p_c29cd1d137eec144: TValue)
        modifies (iset o: object {:nowarn} | true)

    // TryRemove(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_4d84f4466f02c984(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryRemove(`0,`1@).
    method m_2e2afbf04d9eccf6(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    // TryUpdate(`0,`1,`1).
    method m_fbc3756b7d08d302(key: TKey, newValue: TValue, comparisonValue: TValue) returns (result: bool)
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

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // get_Keys.
    method m_bf5a790b4eb28c5e() returns (result: i_b03a45866e2b667c<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // get_Values.
    method m_60c8de2f4a27db8b() returns (result: i_b03a45866e2b667c<TValue>)
        modifies (iset o: object {:nowarn} | true)

    // set_Item(`0,`1).
    method m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

class c_0774679efa2710ee<TKey, TValue> extends t_0774679efa2710ee<TKey, TValue>
{
    function {:axiom} Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // #ctor.
    constructor {:axiom} n_1d477df1d126fb7f()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_7210a6523b1195df(comparer: i_18ece496a0fa9a15?<TKey>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32,System.Int32).
    constructor {:axiom} n_ea693c396f222c89(concurrencyLevel: int32, capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    constructor {:axiom} n_fc20cdbed3a841a9(concurrencyLevel: int32, capacity: int32, comparer: i_18ece496a0fa9a15?<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_b80af02d163e3016(key: TKey, addValueFactory: TKey -> TValue, updateValueFactory: (TKey, TValue) -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_7706d132060d1b26(key: TKey, addValue: TValue, updateValueFactory: (TKey, TValue) -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_b5eb4b595672892c<g_932f98d23b146d84>(key: TKey, addValueFactory: (TKey, g_932f98d23b146d84) -> TValue, updateValueFactory: (TKey, TValue, g_932f98d23b146d84) -> TValue, factoryArgument: g_932f98d23b146d84) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // ContainsKey(`0).
    function {:axiom} m_2994eed38e6c9de4(key: TKey): bool
        reads this

    method {:axiom} m_0ba53fc7946caed8(key: TKey, valueFactory: TKey -> TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5146f8641422cfd0(key: TKey, value: TValue) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_06577458b3451914<g_dd4fd1e743c20a9e>(key: TKey, valueFactory: (TKey, g_dd4fd1e743c20a9e) -> TValue, factoryArgument: g_dd4fd1e743c20a9e) returns (result: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<x_67719fdb14743c46<TKey, TValue>>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_82eda0b8bfd48492(key: TKey, value: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2178017b15c3aaa(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4d84f4466f02c984(item: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2e2afbf04d9eccf6(key: TKey) returns (result: bool, value: TValue)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fbc3756b7d08d302(key: TKey, newValue: TValue, comparisonValue: TValue) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_19d2a1ba3398538f() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bf5a790b4eb28c5e() returns (result: i_b03a45866e2b667c<TKey>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_60c8de2f4a27db8b() returns (result: i_b03a45866e2b667c<TValue>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_814b57b5d2d866de(key: TKey, value: TValue)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Concurrent.ConcurrentBag<T>: its elements are in an order that is not specified.
trait t_ac6555306fa07a2d<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryTake(`0@).
    method m_6ef2e38f7d6c39cb() returns (result: bool, pResult: T)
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
}

class c_ac6555306fa07a2d<T> extends t_ac6555306fa07a2d<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_a2e63c08c7063182()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_6ef2e38f7d6c39cb() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Concurrent.ConcurrentQueue<T>: its elements are given by Elements, from the first to be dequeued.
trait t_677bd0bc88ddaaf0<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // Enqueue(`0).
    method m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryDequeue(`0@).
    method m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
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
}

class c_677bd0bc88ddaaf0<T> extends t_677bd0bc88ddaaf0<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_72650cb8d889afec()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Concurrent.ConcurrentStack<T>: its elements are given by Elements, from the first to be popped.
trait t_d967e8eced7076d0<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // Push(`0).
    method m_c93d41a1a53da70a(item: T)
        modifies (iset o: object {:nowarn} | true)

    // PushRange(`0[]).
    method m_67c931edbcaecd54(items: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // PushRange(`0[],System.Int32,System.Int32).
    method m_3bbdd8d338e3d9b5(items: array<T>, startIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryPop(`0@).
    method m_2103f1c31afa67d2() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryPopRange(`0[]).
    method m_7c2d4bbb1154f63c(items: array<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryPopRange(`0[],System.Int32,System.Int32).
    method m_6e128e3b5f76af97(items: array<T>, startIndex: int32, count: int32) returns (result: int32)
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
}

class c_d967e8eced7076d0<T> extends t_d967e8eced7076d0<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_bf3b6169dc2fd7b8()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c93d41a1a53da70a(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_67c931edbcaecd54(items: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3bbdd8d338e3d9b5(items: array<T>, startIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2103f1c31afa67d2() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_7c2d4bbb1154f63c(items: array<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_6e128e3b5f76af97(items: array<T>, startIndex: int32, count: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Concurrent.BlockingCollection<T>.
trait t_694d1a29091dedf5<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    // Add(`0,System.Threading.CancellationToken).
    method m_9377041aa178ae42(item: T, cancellationToken: x_c9ab34c377e3f669)
        modifies (iset o: object {:nowarn} | true)

    // AddToAny(System.Collections.Concurrent.BlockingCollection{`0}[],`0).
    static method {:axiom} m_3eef34af136d10ad(collections: array<t_694d1a29091dedf5<T>>, item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // AddToAny(System.Collections.Concurrent.BlockingCollection{`0}[],`0,System.Threading.CancellationToken).
    static method {:axiom} m_d79ff035862d9593(collections: array<t_694d1a29091dedf5<T>>, item: T, cancellationToken: x_c9ab34c377e3f669) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // CompleteAdding.
    method m_53d156b60c9313f2()
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // Dispose.
    method m_808e9c29f7a1a044()
        modifies (iset o: object {:nowarn} | true)

    // Take.
    method m_8b862ba45dceddf7() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Take(System.Threading.CancellationToken).
    method m_c236df43dd852d60(cancellationToken: x_c9ab34c377e3f669) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0).
    method m_c2a3085051d38a19(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,System.Int32).
    method m_3155863ad08ae552(item: T, millisecondsTimeout: int32) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryAdd(`0,System.Int32,System.Threading.CancellationToken).
    method m_0cbed47fc9e49379(item: T, millisecondsTimeout: int32, cancellationToken: x_c9ab34c377e3f669) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // TryAddToAny(System.Collections.Concurrent.BlockingCollection{`0}[],`0).
    static method {:axiom} m_ca50da56182aa8ac(collections: array<t_694d1a29091dedf5<T>>, item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryAddToAny(System.Collections.Concurrent.BlockingCollection{`0}[],`0,System.Int32).
    static method {:axiom} m_58ba3de6fe1120b1(collections: array<t_694d1a29091dedf5<T>>, item: T, millisecondsTimeout: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryAddToAny(System.Collections.Concurrent.BlockingCollection{`0}[],`0,System.Int32,System.Threading.CancellationToken).
    static method {:axiom} m_9227eaf4a4b91f2f(collections: array<t_694d1a29091dedf5<T>>, item: T, millisecondsTimeout: int32, cancellationToken: x_c9ab34c377e3f669) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryTake(`0@).
    method m_6ef2e38f7d6c39cb() returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    // TryTake(`0@,System.Int32).
    method m_b4f2a647315336bf(millisecondsTimeout: int32) returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    // TryTake(`0@,System.Int32,System.Threading.CancellationToken).
    method m_14280cecde61abc9(millisecondsTimeout: int32, cancellationToken: x_c9ab34c377e3f669) returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    // get_BoundedCapacity.
    method m_50606f0c2dbc609b() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // get_IsAddingCompleted.
    method m_3b40c13017525508() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // get_IsCompleted.
    method m_5a6d1a978f63acb1() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

class c_694d1a29091dedf5<T> extends t_694d1a29091dedf5<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_11bbcf3658d2699f()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Concurrent.IProducerConsumerCollection{`0}).
    constructor {:axiom} n_72649bd28e0acb77(collection: i_2737c23f05a8dce8<T>)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Collections.Concurrent.IProducerConsumerCollection{`0},System.Int32).
    constructor {:axiom} n_d3bc0fc40989e65a(collection: i_2737c23f05a8dce8<T>, boundedCapacity: int32)
        modifies (iset o: object {:nowarn} | true)

    // #ctor(System.Int32).
    constructor {:axiom} n_597cc2452b537da3(boundedCapacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_9377041aa178ae42(item: T, cancellationToken: x_c9ab34c377e3f669)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_53d156b60c9313f2()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_808e9c29f7a1a044()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_8b862ba45dceddf7() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c236df43dd852d60(cancellationToken: x_c9ab34c377e3f669) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c2a3085051d38a19(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3155863ad08ae552(item: T, millisecondsTimeout: int32) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_0cbed47fc9e49379(item: T, millisecondsTimeout: int32, cancellationToken: x_c9ab34c377e3f669) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_6ef2e38f7d6c39cb() returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_b4f2a647315336bf(millisecondsTimeout: int32) returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_14280cecde61abc9(millisecondsTimeout: int32, cancellationToken: x_c9ab34c377e3f669) returns (result: bool, item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_50606f0c2dbc609b() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3b40c13017525508() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5a6d1a978f63acb1() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}
