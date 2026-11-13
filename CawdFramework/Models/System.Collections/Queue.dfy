// System.Collections.Generic.Queue<T>: a collection whose elements are given by Elements, from the first to be dequeued.
trait t_0a60fe93715c4c4b<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        requires 0 <= arrayIndex as int && arrayIndex as int + |Elements()| <= pArray.Length
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures pArray[arrayIndex..arrayIndex as int + |Elements()|] == Elements()

    // Dequeue.
    method m_d95347458cdbd676() returns (result: T)
        requires |Elements()| > 0
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(Elements())[0]
        ensures Elements() == old(Elements())[1..]

    // Enqueue(`0).
    method m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    // EnsureCapacity(System.Int32).
    method m_1a86a1428db28080(capacity: int32) returns (result: int32)
        requires 0 <= capacity
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result >= capacity

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        requires |Elements()| > 0
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[0]

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures fresh(result) && result[..] == Elements() && Elements() == old(Elements())

    // TrimExcess.
    method m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // TrimExcess(System.Int32).
    method m_d17c7f1e3080d259(capacity: int32)
        requires |Elements()| <= capacity as int
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // TryDequeue(`0@).
    method m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)
        ensures result == (|old(Elements())| > 0)
        ensures result ==> pResult == old(Elements())[0] && Elements() == old(Elements())[1..]
        ensures !result ==> Elements() == old(Elements())

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == (|Elements()| > 0)
        ensures result ==> pResult == Elements()[0]

    // get_Capacity.
    method m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result as int >= |Elements()|

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_0a60fe93715c4c4b<T> extends t_0a60fe93715c4c4b<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_8c40e822da6b5ce9()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Int32).
    constructor {:axiom} n_0974bcafb72da68b(capacity: int32)
        requires 0 <= capacity
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        requires 0 <= arrayIndex as int && arrayIndex as int + |Elements()| <= pArray.Length
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures pArray[arrayIndex..arrayIndex as int + |Elements()|] == Elements()

    method {:axiom} m_d95347458cdbd676() returns (result: T)
        requires |Elements()| > 0
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(Elements())[0]
        ensures Elements() == old(Elements())[1..]

    method {:axiom} m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    method {:axiom} m_1a86a1428db28080(capacity: int32) returns (result: int32)
        requires 0 <= capacity
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result >= capacity

    method {:axiom} m_d5fa5ccb11de722d() returns (result: T)
        requires |Elements()| > 0
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == Elements()[0]

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures fresh(result) && result[..] == Elements() && Elements() == old(Elements())

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_d17c7f1e3080d259(capacity: int32)
        requires |Elements()| <= capacity as int
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)
        ensures result == (|old(Elements())| > 0)
        ensures result ==> pResult == old(Elements())[0] && Elements() == old(Elements())[1..]
        ensures !result ==> Elements() == old(Elements())

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result == (|Elements()| > 0)
        ensures result ==> pResult == Elements()[0]

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures result as int >= |Elements()|
}
