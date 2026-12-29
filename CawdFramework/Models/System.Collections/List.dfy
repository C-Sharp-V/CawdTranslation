// System.Collections.Generic.List<T>: a collection whose elements are given by Elements (see the Foreach Statement section of the translation library
// specification). ArgumentOutOfRangeException, thrown for an index out of range, is a precondition.
// As a derivable class, it has no fields, and a class that derives from it redeclares its methods without body with their clauses, which the builder
// copies to the manifest (see the Derivable Classes section of the framework specification).
trait t_e1144ecedee9ca69<T> extends object, i_21d5deb6da6174ae<T>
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

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }

    // set_Item(System.Int32,`0).
    method m_3b151d9fa2a2746e(index: int32, value: T)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := value]

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    // AddRange(System.Collections.Generic.IEnumerable{`0}): the translation gives the elements of the argument at the time of the call (see the Copied
    // Sequences section of the translation library specification). As for Add, the number of elements is assumed to remain in the range of int.
    method m_f306276446bc8789(collection: seq<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + collection

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // IndexOf(`0): the equality of the elements, EqualityComparer<T>.Default, is not known to Dafny, so the result is only an index of the list, or -1.
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|

    // Remove(`0): removes the first element equal to the item, for an equality that is not known to Dafny, so the removed index is not known.
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result ==> exists i :: 0 <= i < |old(Elements())| && Elements() == old(Elements())[..i] + old(Elements())[i + 1..]
        ensures !result ==> Elements() == old(Elements())

    // FindIndex(System.Predicate{`0}): Invoke is a method, so the elements that match cannot be stated; the result is only an index of the list, or -1. The
    // predicate is assumed not to change the list, which .NET doesn't detect.
    method m_4903c717dd63a046(matchPredicate: t_0e807f29ee2bfd35<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|

    // TrueForAll(System.Predicate{`0}): true for an empty list. The predicate is assumed not to change the list, as for FindIndex.
    method m_5af5a1d222a17dd5(matchPredicate: t_0e807f29ee2bfd35<T>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures |Elements()| == 0 ==> result

    // Sort(System.Comparison{`0}): the elements are reordered. Invoke is a method, so the order for the comparison cannot be stated, and .NET throws
    // ArgumentException for a comparison that is not consistent, which is assumed not to happen.
    method m_91063752623980e4(comparison: t_93d5b3d46ff65ac7<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures |Elements()| == |old(Elements())|
        ensures multiset(Elements()) == multiset(old(Elements()))

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]

    // ToArray.
    method m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures fresh(result) && result[..] == Elements() && Elements() == old(Elements())
}

class c_e1144ecedee9ca69<T> extends t_e1144ecedee9ca69<T>
{
    // #ctor.
    constructor {:axiom} n_64f78ae5f8cea40d()
        ensures Elements() == []

    // #ctor(System.Int32).
    constructor {:axiom} n_b49d70a5a5dc3f75(capacity: int32)
        requires 0 <= capacity
        ensures Elements() == []

    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_3b151d9fa2a2746e(index: int32, value: T)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[index := value]

    method {:axiom} m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + [item]

    method {:axiom} m_f306276446bc8789(collection: seq<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements()) + collection

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures result ==> exists i :: 0 <= i < |old(Elements())| && Elements() == old(Elements())[..i] + old(Elements())[i + 1..]
        ensures !result ==> Elements() == old(Elements())

    method {:axiom} m_4903c717dd63a046(matchPredicate: t_0e807f29ee2bfd35<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures -1 <= result as int < |Elements()|

    method {:axiom} m_5af5a1d222a17dd5(matchPredicate: t_0e807f29ee2bfd35<T>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())
        ensures |Elements()| == 0 ==> result

    method {:axiom} m_91063752623980e4(comparison: t_93d5b3d46ff65ac7<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures |Elements()| == |old(Elements())|
        ensures multiset(Elements()) == multiset(old(Elements()))

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        requires 0 <= index as int < |Elements()|
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())[..index] + old(Elements())[index + 1..]

    method {:axiom} m_75f59cc26c28efb2() returns (result: array<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures fresh(result) && result[..] == Elements() && Elements() == old(Elements())
}
