// System.Collections.Generic.Stack<T>: a collection whose elements are given by Elements, from the first to be popped.
trait t_d484a82a8ad42c33<T> extends object, i_47b64351a3ef8fb7<T>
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

    // EnsureCapacity(System.Int32).
    method m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Pop.
    method m_4d616d53988e27e9() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Push(`0).
    method m_c93d41a1a53da70a(item: T)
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

    // TryPeek(`0@).
    method m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    // TryPop(`0@).
    method m_2103f1c31afa67d2() returns (result: bool, pResult: T)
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

class c_d484a82a8ad42c33<T> extends t_d484a82a8ad42c33<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_6d91a39e551ec0a4()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Int32).
    constructor {:axiom} n_c267d58d1ed461d7(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a86a1428db28080(capacity: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4d616d53988e27e9() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c93d41a1a53da70a(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5d9c864c6a239579()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d17c7f1e3080d259(capacity: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4011aa6d3a38681() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2103f1c31afa67d2() returns (result: bool, pResult: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d89e4883f1e717ba() returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}
