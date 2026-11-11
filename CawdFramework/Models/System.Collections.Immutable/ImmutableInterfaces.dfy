// The interfaces of the immutable collections. Their methods that return a modified collection return a new instance.

// System.Collections.Immutable.IImmutableList<T>.
trait i_9886caf5c2ca69e1<T> extends object, i_21d5deb6da6174ae<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(value: T) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // IndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_69096cbb99fdc593(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Insert(System.Int32,`0).
    method m_88474373f26e0a93(index: int32, element: T) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_66d4d2817f2dc178(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_4cb2243fa76b8e00(value: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // RemoveRange(System.Int32,System.Int32).
    method m_5371dd1038580412(index: int32, count: int32) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // Replace(`0,`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_affbf8d5b1f86a53(oldValue: T, newValue: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)

    // SetItem(System.Int32,`0).
    method m_bcb549d61a330ebb(index: int32, value: T) returns (result: i_9886caf5c2ca69e1<T>)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Immutable.IImmutableDictionary<TKey, TValue>.
trait i_071fb21683d7b7c5<TKey, TValue> extends object, i_eba4d1fc94287c79<TKey, TValue>
{
    function Elements(): BoundedSeq<x_67719fdb14743c46<TKey, TValue>>
        reads this

    // Add(`0,`1).
    method m_db41e5999db124bc(key: TKey, value: TValue) returns (result: i_071fb21683d7b7c5<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: i_071fb21683d7b7c5<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(System.Collections.Generic.KeyValuePair{`0,`1}).
    method m_767b2fc17b0f54af(pair: x_67719fdb14743c46<TKey, TValue>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(key: TKey) returns (result: i_071fb21683d7b7c5<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // SetItem(`0,`1).
    method m_106ab2ada9d497c0(key: TKey, value: TValue) returns (result: i_071fb21683d7b7c5<TKey, TValue>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetKey(`0,`0@).
    method m_ebe7331f9e82ad1d(equalKey: TKey) returns (result: bool, actualKey: TKey)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Immutable.IImmutableSet<T>.
trait i_3f93b1a5118b565e<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(value: T) returns (result: i_3f93b1a5118b565e<T>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: i_3f93b1a5118b565e<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(`0).
    method m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // Remove(`0).
    method m_a0e61044cdf27576(value: T) returns (result: i_3f93b1a5118b565e<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`0@).
    method m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Immutable.IImmutableQueue<T>: its elements are given by Elements, from the first to be dequeued.
trait i_ec55af2646b829ac<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd() returns (result: i_ec55af2646b829ac<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Dequeue.
    method m_d95347458cdbd676() returns (result: i_ec55af2646b829ac<T>)
        modifies (iset o: object {:nowarn} | true)

    // Enqueue(`0).
    method m_32371e3ca4824e0b(value: T) returns (result: i_ec55af2646b829ac<T>)
        modifies (iset o: object {:nowarn} | true)

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Immutable.IImmutableStack<T>: its elements are given by Elements, from the first to be popped.
trait i_7e457e96a0815210<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd() returns (result: i_7e457e96a0815210<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Pop.
    method m_4d616d53988e27e9() returns (result: i_7e457e96a0815210<T>)
        modifies (iset o: object {:nowarn} | true)

    // Push(`0).
    method m_c93d41a1a53da70a(value: T) returns (result: i_7e457e96a0815210<T>)
        modifies (iset o: object {:nowarn} | true)

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}
