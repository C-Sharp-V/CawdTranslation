// System.Collections.Generic.HashSet<T>: a derivable collection whose elements are given by Elements, in an order that is not specified.
// As a derivable class, it has no fields, and a class that derives from it redeclares its functions and methods without body with their clauses, which the
// builder copies to the manifest (see the Derivable Classes section of the framework specification).
// The elements are compared with the comparer of the set, which Dafny doesn't know: the clauses state which elements the set contains with Contains, never
// with the equality of Dafny, except for the element that Add inserts.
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

    // Contains(`0): an element that the set contains is equal, for its comparer, to one of its elements.
    function m_1a7a0df50e033b17(item: T): bool
        reads this
        ensures m_1a7a0df50e033b17(item) ==> |Elements()| > 0

    // Add(`0).
    method m_173b62318bdbb4ec(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == !old(m_1a7a0df50e033b17(item))
        ensures m_1a7a0df50e033b17(item)
        ensures result ==> |Elements()| == |old(Elements())| + 1 && item in Elements()
        ensures !result ==> Elements() == old(Elements())
        ensures forall x: T :: old(allocated(x)) ==> (old(m_1a7a0df50e033b17(x)) ==> m_1a7a0df50e033b17(x))
        ensures !result ==> forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) == old(m_1a7a0df50e033b17(x)))

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall x: T :: !m_1a7a0df50e033b17(x)

    // Remove(`0): another element equal to the element for the comparer is removed too, so the other elements are not known to remain.
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_1a7a0df50e033b17(item))
        ensures !m_1a7a0df50e033b17(item)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) ==> old(m_1a7a0df50e033b17(x)))
        ensures !result ==> forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) == old(m_1a7a0df50e033b17(x)))
}

class c_730546d67c4bd7c3<T> extends t_730546d67c4bd7c3<T>
{
    // #ctor.
    constructor {:axiom} n_7a64bd8820c32117()
        ensures Elements() == []
        ensures forall x: T :: !m_1a7a0df50e033b17(x)

    // #ctor(System.Collections.Generic.IEqualityComparer{`0}): the comparer is not known to Dafny, as for the default comparer, and its parameter has the type
    // object? (see the Comparer Parameters section of the framework specification).
    constructor {:axiom} n_1b68da29a5379f90(comparer: object?)
        ensures Elements() == []
        ensures forall x: T :: !m_1a7a0df50e033b17(x)

    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    function {:axiom} m_1a7a0df50e033b17(item: T): bool
        reads this
        ensures m_1a7a0df50e033b17(item) ==> |Elements()| > 0

    method {:axiom} m_173b62318bdbb4ec(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == !old(m_1a7a0df50e033b17(item))
        ensures m_1a7a0df50e033b17(item)
        ensures result ==> |Elements()| == |old(Elements())| + 1 && item in Elements()
        ensures !result ==> Elements() == old(Elements())
        ensures forall x: T :: old(allocated(x)) ==> (old(m_1a7a0df50e033b17(x)) ==> m_1a7a0df50e033b17(x))
        ensures !result ==> forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) == old(m_1a7a0df50e033b17(x)))

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []
        ensures forall x: T :: !m_1a7a0df50e033b17(x)

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result == old(m_1a7a0df50e033b17(item))
        ensures !m_1a7a0df50e033b17(item)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())
        ensures forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) ==> old(m_1a7a0df50e033b17(x)))
        ensures !result ==> forall x: T :: old(allocated(x)) ==> (m_1a7a0df50e033b17(x) == old(m_1a7a0df50e033b17(x)))
}
