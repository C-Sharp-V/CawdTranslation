// System.Collections.Immutable.ImmutableSortedSet<T> and its builder, collections whose elements are in the order of their comparer.

// ImmutableSortedSet<T>.
trait t_040d7dc2d7bc70a3<T> extends object, i_28c15bcdd6c0baaf<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(value: T) returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(`0).
    method m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // IndexOf(`0).
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // ItemRef(System.Int32).
    method m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(value: T) returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    // ToBuilder.
    method m_afccccfa121fc2ca() returns (result: t_4fca545616892eb3<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`0@).
    method m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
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

class c_040d7dc2d7bc70a3<T> extends t_040d7dc2d7bc70a3<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_173b62318bdbb4ec(value: T) returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(value: T) returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_afccccfa121fc2ca() returns (result: t_4fca545616892eb3<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// ImmutableSortedSet<T>.Builder.
trait t_4fca545616892eb3<T> extends object, i_47b64351a3ef8fb7<T>
{
    function Elements(): BoundedSeq<T>
        reads this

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

    // IndexOf(`0).
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // ItemRef(System.Int32).
    method m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ToImmutable.
    method m_d256d00e9601d83a() returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`0@).
    method m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }
}

class c_4fca545616892eb3<T> extends t_4fca545616892eb3<T>
{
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

    method {:axiom} m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d256d00e9601d83a() returns (result: t_040d7dc2d7bc70a3<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)
}
