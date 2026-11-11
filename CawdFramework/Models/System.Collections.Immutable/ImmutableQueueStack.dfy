// System.Collections.Immutable.ImmutableQueue<T> and ImmutableStack<T>.

// ImmutableQueue<T>: its elements are given by Elements, from the first to be dequeued.
trait t_87c31ebc4a3dde7d<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Dequeue.
    method m_d95347458cdbd676() returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)

    // Dequeue(`0@).
    method m_504fd9e502f9131b() returns (result: t_87c31ebc4a3dde7d<T>, value: T)
        modifies (iset o: object {:nowarn} | true)

    // Enqueue(`0).
    method m_32371e3ca4824e0b(value: T) returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // PeekRef.
    method m_d3ef13d0d9f71247() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

class c_87c31ebc4a3dde7d<T> extends t_87c31ebc4a3dde7d<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_d95347458cdbd676() returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_504fd9e502f9131b() returns (result: t_87c31ebc4a3dde7d<T>, value: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_32371e3ca4824e0b(value: T) returns (result: t_87c31ebc4a3dde7d<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d3ef13d0d9f71247() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// ImmutableStack<T>: its elements are given by Elements, from the first to be popped.
trait t_af6aac2374e0545b<T> extends object
{
    function Elements(): BoundedSeq<T>
        reads this

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Peek.
    method m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // PeekRef.
    method m_d3ef13d0d9f71247() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Pop.
    method m_4d616d53988e27e9() returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)

    // Pop(`0@).
    method m_6af6744b4a72d6ff() returns (result: t_af6aac2374e0545b<T>, value: T)
        modifies (iset o: object {:nowarn} | true)

    // Push(`0).
    method m_c93d41a1a53da70a(value: T) returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)

    // get_Empty.
    static method {:axiom} m_1a29d671420f2c4b() returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)

    // get_IsEmpty.
    method m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

class c_af6aac2374e0545b<T> extends t_af6aac2374e0545b<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_d5fa5ccb11de722d() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d3ef13d0d9f71247() returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4d616d53988e27e9() returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_6af6744b4a72d6ff() returns (result: t_af6aac2374e0545b<T>, value: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_c93d41a1a53da70a(value: T) returns (result: t_af6aac2374e0545b<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}
