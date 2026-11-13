// The collections of System.Collections.ObjectModel that System.ObjectModel contains, derived from Collection<T> and ReadOnlyCollection<T>. Their events
// are not declared, since the translation library does not support events.

// System.Collections.ObjectModel.KeyedCollection<TKey, TItem>: an abstract collection whose items have a key. Its Contains(`0) and Remove(`0),
// which take a key, are not declared: they have the signatures of the methods of Collection<TItem> that take an item.
trait t_83d1328139c9566c<TKey, TItem> extends object, t_dd8348db862989bc<TItem>
{
    function Elements(): BoundedSeq<TItem>
        reads this

    // TryGetValue(`0,`1@).
    method m_c2178017b15c3aaa(key: TKey) returns (result: bool, item: TItem)
        modifies (iset o: object {:nowarn} | true)

    // get_Comparer.
    method m_19d2a1ba3398538f() returns (result: i_18ece496a0fa9a15<TKey>)
        modifies (iset o: object {:nowarn} | true)
}

// System.Collections.ObjectModel.ObservableCollection<T>: it has the contracts of Collection<T>, which hold since a handler of its events, which could
// modify it, cannot be added by translated code.
trait t_a2271b2f3a407731<T> extends object, t_dd8348db862989bc<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // Move(System.Int32,System.Int32).
    method m_1e6a6009146b19ba(oldIndex: int32, newIndex: int32)
        modifies (iset o: object {:nowarn} | true)
}

class c_a2271b2f3a407731<T> extends t_a2271b2f3a407731<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor.
    constructor {:axiom} n_6bf9f18afc181d62()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // #ctor(System.Collections.Generic.List{`0}).
    constructor {:axiom} n_498b831daf777b15(list: t_e1144ecedee9ca69<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1e6a6009146b19ba(oldIndex: int32, newIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_173b62318bdbb4ec(p_3be1d80830f5f394: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [p_3be1d80830f5f394]

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(p_9d37afdbfa9f488e: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(p_3e4e09d4c2fac9c5: array<T>, p_1e5ef22ba3fa5ebd: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(p_5d307e1435f9c484: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures -1 <= result as int < |Elements()|
        ensures Elements() == old(Elements())

    method {:axiom} m_88474373f26e0a93(p_e3090f67aba1a80f: int32, p_3c704f1ddefe5406: T)
        requires 0 <= p_e3090f67aba1a80f as int <= |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..p_e3090f67aba1a80f] + [p_3c704f1ddefe5406] + old(Elements())[p_e3090f67aba1a80f..]

    method {:axiom} m_a0e61044cdf27576(p_a7e87286c4f42301: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result ==> |Elements()| == |old(Elements())| - 1
        ensures !result ==> Elements() == old(Elements())

    method {:axiom} m_e9556fa17c7b979d(p_ae2964caf1f34a01: int32)
        requires 0 <= p_ae2964caf1f34a01 as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..p_ae2964caf1f34a01] + old(Elements())[p_ae2964caf1f34a01 + 1..]

    method {:axiom} m_3b151d9fa2a2746e(p_40a617c12c304d96: int32, p_83dfbc773cea8769: T)
        requires 0 <= p_40a617c12c304d96 as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[p_40a617c12c304d96 := p_83dfbc773cea8769]
}

// System.Collections.ObjectModel.ReadOnlyObservableCollection<T>. Its static Empty is not declared: it hides that of ReadOnlyCollection<T>.
trait t_0e8d43d0ca34eb4e<T> extends object, t_cb2221685904f182<T>
{
    function Elements(): BoundedSeq<T>
        reads this
}

class c_0e8d43d0ca34eb4e<T> extends t_0e8d43d0ca34eb4e<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    // #ctor(System.Collections.ObjectModel.ObservableCollection{`0}).
    constructor {:axiom} n_6846ef92f1d37712(list: t_a2271b2f3a407731<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_1a7a0df50e033b17(p_00af56921561f43f: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_003db5cb9b4c9ae1(p_d486a8e8f7b83233: array<T>, p_138f3398fb09fb65: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(p_8959365957725144: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
}
