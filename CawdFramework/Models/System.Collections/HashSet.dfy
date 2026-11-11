// System.Collections.Generic.HashSet<T>: a collection whose elements are given by Elements, in an order that is not specified.
trait t_730546d67c4bd7c3<T> extends object, i_28c15bcdd6c0baaf<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // Add(`0).
    method m_173b62318bdbb4ec(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

class c_730546d67c4bd7c3<T> extends t_730546d67c4bd7c3<T>
{
    // #ctor.
    constructor {:axiom} n_7a64bd8820c32117()
        ensures Elements() == []

    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_173b62318bdbb4ec(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}
