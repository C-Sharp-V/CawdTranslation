// System.Collections.Immutable.ImmutableList<T> and its builder. The methods of the list that return a modified list return a new instance.

// ImmutableList<T>: a list whose elements are given by Elements, from the first.
trait t_b062f304002a1635<T> extends object, i_21d5deb6da6174ae<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }

    // Add(`0).
    method m_173b62318bdbb4ec(value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // BinarySearch(`0).
    method m_4f7019b7809c1106(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    // Contains(`0).
    method m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // ConvertAll``1(System.Func{`0,``0}).
    method m_c22fa6e99ef0b511<g_352bbbf46f50c6cc>(converter: T -> g_352bbbf46f50c6cc) returns (result: t_b062f304002a1635<g_352bbbf46f50c6cc>)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(System.Int32,`0[],System.Int32,System.Int32).
    method m_5f1d0985b1b911ef(index: int32, pArray: array<T>, arrayIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(`0[]).
    method m_3358248ced21574e(pArray: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    // GetRange(System.Int32,System.Int32).
    method m_cc43278e3238ebd1(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0).
    method m_fdb181ca923150f6(value: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_69096cbb99fdc593(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Insert(System.Int32,`0).
    method m_88474373f26e0a93(index: int32, item: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // ItemRef(System.Int32).
    method m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_66d4d2817f2dc178(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_4cb2243fa76b8e00(value: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // RemoveRange(System.Int32,System.Int32).
    method m_5371dd1038580412(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Replace(`0,`0).
    method m_b6c7173f5aeef636(oldValue: T, newValue: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Replace(`0,`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_affbf8d5b1f86a53(oldValue: T, newValue: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Reverse.
    method m_fae1c6f105d6fca1() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Reverse(System.Int32,System.Int32).
    method m_3ec7d63201659c58(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // SetItem(System.Int32,`0).
    method m_bcb549d61a330ebb(index: int32, value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // Sort.
    method m_bec69036aa27e7fa() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // ToBuilder.
    method m_afccccfa121fc2ca() returns (result: t_e7fe21dca88ee868<T>)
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

class c_b062f304002a1635<T> extends t_b062f304002a1635<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_173b62318bdbb4ec(value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4f7019b7809c1106(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)
        ensures result.Elements() == [] && Elements() == old(Elements())

    method {:axiom} m_1a7a0df50e033b17(value: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_c22fa6e99ef0b511<g_352bbbf46f50c6cc>(converter: T -> g_352bbbf46f50c6cc) returns (result: t_b062f304002a1635<g_352bbbf46f50c6cc>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5f1d0985b1b911ef(index: int32, pArray: array<T>, arrayIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3358248ced21574e(pArray: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_cc43278e3238ebd1(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(value: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_69096cbb99fdc593(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_88474373f26e0a93(index: int32, item: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_66d4d2817f2dc178(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4cb2243fa76b8e00(value: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_e9556fa17c7b979d(index: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5371dd1038580412(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_b6c7173f5aeef636(oldValue: T, newValue: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_affbf8d5b1f86a53(oldValue: T, newValue: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fae1c6f105d6fca1() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3ec7d63201659c58(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bcb549d61a330ebb(index: int32, value: T) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bec69036aa27e7fa() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_afccccfa121fc2ca() returns (result: t_e7fe21dca88ee868<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_73ef0feffe790246() returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
}

// ImmutableList<T>.Builder: a mutable list, whose elements are given by Elements.
trait t_e7fe21dca88ee868<T> extends object, i_21d5deb6da6174ae<T>
{
    function Elements(): BoundedSeq<T>
        reads this

    // get_Item(System.Int32).
    function m_6e1a0409b6d2f3f1(index: int32): (result: T)
        reads this
        requires 0 <= index as int < |Elements()|
        ensures result == Elements()[index]
    {
        Elements()[index]
    }

    // Add(`0).
    method m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    // BinarySearch(`0).
    method m_4f7019b7809c1106(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Clear.
    method m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    // Contains(`0).
    method m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    // ConvertAll``1(System.Func{`0,``0}).
    method m_c22fa6e99ef0b511<g_352bbbf46f50c6cc>(converter: T -> g_352bbbf46f50c6cc) returns (result: t_b062f304002a1635<g_352bbbf46f50c6cc>)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(System.Int32,`0[],System.Int32,System.Int32).
    method m_5f1d0985b1b911ef(index: int32, pArray: array<T>, arrayIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(`0[]).
    method m_3358248ced21574e(pArray: array<T>)
        modifies (iset o: object {:nowarn} | true)

    // CopyTo(`0[],System.Int32).
    method m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    // GetRange(System.Int32,System.Int32).
    method m_cc43278e3238ebd1(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0).
    method m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0,System.Int32).
    method m_937662b03ca032ac(item: T, index: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0,System.Int32,System.Int32).
    method m_d4ab03e32a2ceb0b(item: T, index: int32, count: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // IndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_69096cbb99fdc593(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Insert(System.Int32,`0).
    method m_88474373f26e0a93(index: int32, item: T)
        modifies (iset o: object {:nowarn} | true)

    // ItemRef(System.Int32).
    method m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0).
    method m_fd5566a3fa1f5abc(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0,System.Int32).
    method m_33d104337ccbc539(item: T, startIndex: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0,System.Int32,System.Int32).
    method m_a478f69e937a56a0(item: T, startIndex: int32, count: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // LastIndexOf(`0,System.Int32,System.Int32,System.Collections.Generic.IEqualityComparer{`0}).
    method m_66d4d2817f2dc178(item: T, startIndex: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0).
    method m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // Remove(`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_4cb2243fa76b8e00(item: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    // RemoveAt(System.Int32).
    method m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    // RemoveRange(System.Int32,System.Int32).
    method m_5371dd1038580412(index: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    // Replace(`0,`0).
    method m_b6c7173f5aeef636(oldValue: T, newValue: T)
        modifies (iset o: object {:nowarn} | true)

    // Replace(`0,`0,System.Collections.Generic.IEqualityComparer{`0}).
    method m_affbf8d5b1f86a53(oldValue: T, newValue: T, equalityComparer: i_18ece496a0fa9a15?<T>)
        modifies (iset o: object {:nowarn} | true)

    // Reverse.
    method m_fae1c6f105d6fca1()
        modifies (iset o: object {:nowarn} | true)

    // Reverse(System.Int32,System.Int32).
    method m_3ec7d63201659c58(index: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    // Sort.
    method m_bec69036aa27e7fa()
        modifies (iset o: object {:nowarn} | true)

    // ToImmutable.
    method m_d256d00e9601d83a() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    // get_Count.
    function m_da35e7cb300d1e2c(): (result: int32)
        reads this
        ensures result as int == |Elements()|
    {
        |Elements()| as int32
    }

    // set_Item(System.Int32,`0).
    method m_3b151d9fa2a2746e(index: int32, value: T)
        modifies (iset o: object {:nowarn} | true)
}

class c_e7fe21dca88ee868<T> extends t_e7fe21dca88ee868<T>
{
    function {:axiom} Elements(): BoundedSeq<T>
        reads this

    method {:axiom} m_173b62318bdbb4ec(item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4f7019b7809c1106(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_83b12c2216efb4fd()
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == []

    method {:axiom} m_1a7a0df50e033b17(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)
        ensures Elements() == old(Elements())

    method {:axiom} m_c22fa6e99ef0b511<g_352bbbf46f50c6cc>(converter: T -> g_352bbbf46f50c6cc) returns (result: t_b062f304002a1635<g_352bbbf46f50c6cc>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5f1d0985b1b911ef(index: int32, pArray: array<T>, arrayIndex: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3358248ced21574e(pArray: array<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_003db5cb9b4c9ae1(pArray: array<T>, arrayIndex: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_cc43278e3238ebd1(index: int32, count: int32) returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fdb181ca923150f6(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_937662b03ca032ac(item: T, index: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d4ab03e32a2ceb0b(item: T, index: int32, count: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_69096cbb99fdc593(item: T, index: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_88474373f26e0a93(index: int32, item: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_ef952f551695f649(index: int32) returns (result: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fd5566a3fa1f5abc(item: T) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_33d104337ccbc539(item: T, startIndex: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a478f69e937a56a0(item: T, startIndex: int32, count: int32) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_66d4d2817f2dc178(item: T, startIndex: int32, count: int32, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_a0e61044cdf27576(item: T) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_4cb2243fa76b8e00(item: T, equalityComparer: i_18ece496a0fa9a15?<T>) returns (result: bool)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_e9556fa17c7b979d(index: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_5371dd1038580412(index: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_b6c7173f5aeef636(oldValue: T, newValue: T)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_affbf8d5b1f86a53(oldValue: T, newValue: T, equalityComparer: i_18ece496a0fa9a15?<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_fae1c6f105d6fca1()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3ec7d63201659c58(index: int32, count: int32)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_bec69036aa27e7fa()
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_d256d00e9601d83a() returns (result: t_b062f304002a1635<T>)
        modifies (iset o: object {:nowarn} | true)

    method {:axiom} m_3b151d9fa2a2746e(index: int32, value: T)
        modifies (iset o: object {:nowarn} | true)
}
