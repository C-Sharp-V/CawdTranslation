// System.Collections.Generic.SortedSet<T>: a collection whose elements are given by Elements, in the order of its comparer.
trait t_6fd40e6663d4edf2<T> extends object, i_28c15bcdd6c0baaf<T>
{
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

    // get_Max: the default value of T for an empty set.
    method m_fcdd721ecc4cc36c() returns (result: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // get_Min: the default value of T for an empty set.
    method m_7278e4b2ae66963b() returns (result: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
}

class c_6fd40e6663d4edf2<T> extends t_6fd40e6663d4edf2<T>
{
    // #ctor.
    constructor {:axiom} n_be31228aa1dede34()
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

    method {:axiom} m_fcdd721ecc4cc36c() returns (result: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_7278e4b2ae66963b() returns (result: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
}
