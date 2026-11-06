// The structures of System.Runtime that the framework declares, as datatypes (see the Readonly Structures section of the translation library
// specification). The y_ constructor of a datatype without fields is the default value of the structure.

// System.HashCode: only its static method Combine<T1, T2> is declared. Its values are not supported, since the .NET structure is not readonly.
datatype x_d26840e9df445d5e = y_d26840e9df445d5e
{
    // Combine``2(``0,``1): a method, since its result depends on the GetHashCode methods of its arguments, which can read mutable state.
    static method {:axiom} m_75fbab2e434a3e95<T1, T2>(value1: T1, value2: T2) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}

// System.Threading.CancellationToken: a readonly structure without fields, so that its default value exists, whose members are methods.
datatype x_c9ab34c377e3f669 = y_c9ab34c377e3f669
{
    // #ctor(System.Boolean).
    static method {:axiom} n_785e495998a8b879(canceled: bool) returns (result: x_c9ab34c377e3f669)
        modifies (iset o: object {:nowarn} | true)

    // get_None.
    static method {:axiom} m_a879d20410dfd510() returns (result: x_c9ab34c377e3f669)
        modifies (iset o: object {:nowarn} | true)

    // get_CanBeCanceled.
    method {:axiom} m_e3acf6dc2442291b() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // get_IsCancellationRequested.
    method {:axiom} m_53b5cd8116010338() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // ThrowIfCancellationRequested: its contract documents no exception, so it cannot throw (see the Throwing Methods section).
    method {:axiom} m_5f04226693af20a0()
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.Generic.KeyValuePair<TKey, TValue>: a readonly structure, whose getters are framework functions that read no mutable state.
datatype x_67719fdb14743c46<TKey, TValue> = y_67719fdb14743c46(PairKey: TKey, PairValue: TValue)
{
    // #ctor(`0,`1).
    static method n_c974caa90e860a67(key: TKey, value: TValue) returns (result: x_67719fdb14743c46<TKey, TValue>)
        ensures result == y_67719fdb14743c46(key, value)
    {
        result := y_67719fdb14743c46(key, value);
    }

    // get_Key.
    function m_13a89a8f2e310d66(): TKey
    {
        PairKey
    }

    // get_Value.
    function m_9b8164f2825904bd(): TValue
    {
        PairValue
    }

    // Deconstruct(`0@,`1@): the out parameters are the return values of the method.
    method m_5681fbb551379e33() returns (key: TKey, value: TValue)
        ensures key == PairKey && value == PairValue
    {
        key := PairKey;
        value := PairValue;
    }
}
