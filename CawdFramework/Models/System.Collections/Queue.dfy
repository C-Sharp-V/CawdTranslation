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
        modifies (iset o: object {:nowarn} | true)

    // Dequeue.
    method m_d95347458cdbd676() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Enqueue(`0).
    method m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)

    // EnsureCapacity(System.Int32).
    method m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // TrimExcess.
    method m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    // TrimExcess(System.Int32).
    method m_d17c7f1e3080d259(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    // TryDequeue(`0@).
    method m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // get_Capacity.
    method m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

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
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d95347458cdbd676() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_32371e3ca4824e0b(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d17c7f1e3080d259(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d7503dd23aac9e32() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}
