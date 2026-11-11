// System.Collections.Generic.LinkedList<T>: a collection whose elements are given by Elements, from the first node. The members that use LinkedListNode<T>
// are not declared, since the type is not.
trait t_41c3eabadc01dd47<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // RemoveFirst.
    method m_54549fcf2e1ac917()
        modifies (iset o: object {:nowarn} | true)

    // RemoveLast.
    method m_1b0ce66129df3c7a()
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_41c3eabadc01dd47<T> extends t_41c3eabadc01dd47<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_eb31c1816e9d294f()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_54549fcf2e1ac917()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1b0ce66129df3c7a()
        modifies (iset o: object {:nowarn} | true)
}
