// System.Collections.Immutable.ImmutableHashSet<T> and its builder, collections whose elements are in an order that is not specified.

// ImmutableHashSet<T>.
trait t_981dda0086ba7c88<T> extends object, i_28c15bcdd6c0baaf<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Add(`0).
    method m_173b62318bdbb4ec(item: T) returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    // ToBuilder.
    method m_afccccfa121fc2ca() returns (result: t_72aef6e404d40ddd<T>)
        modifies (iset o: object {:nowarn} | true)

    // TryGetValue(`0,`0@).
    method m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)

    // WithComparer(System.Collections.Generic.IEqualityComparer{`0}).
    method m_af76657fa5005227(equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_981dda0086ba7c88<T>)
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

    // get_KeyComparer.
    method m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)
}

class c_981dda0086ba7c88<T> extends t_981dda0086ba7c88<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_173b62318bdbb4ec(item: T) returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_afccccfa121fc2ca() returns (result: t_72aef6e404d40ddd<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_af76657fa5005227(equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)
}

// ImmutableHashSet<T>.Builder.
trait t_72aef6e404d40ddd<T> extends object, i_47b64351a3ef8fb7<T>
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

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ToImmutable.
    method m_d256d00e9601d83a() returns (result: t_981dda0086ba7c88<T>)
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

    // get_KeyComparer.
    method m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)

    // set_KeyComparer(System.Collections.Generic.IEqualityComparer{`0}).
    method m_5a9e91ad6e79d658(value: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)
}

class c_72aef6e404d40ddd<T> extends t_72aef6e404d40ddd<T>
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

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d256d00e9601d83a() returns (result: t_981dda0086ba7c88<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a1a4bf3a582fb5b3(equalValue: T) returns (result: bool, actualValue: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_2021f16385a82aa3() returns (result: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5a9e91ad6e79d658(value: i_18ece496a0fa9a15<T>)
        modifies (iset o: object {:nowarn} | true)
}
