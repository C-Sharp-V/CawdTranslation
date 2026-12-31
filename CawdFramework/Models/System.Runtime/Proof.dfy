// The functions of the contract helpers, the members of the class Proof (see the Contract Helpers section of the translation library specification).

// HasSameElements: the same elements, each one the same number of times, in any order. The postcondition states what a caller needs to know that a condition
// true for all the elements of one sequence is true for all those of the other, which Dafny doesn't deduce from the multisets. It states it twice, since the
// conditions on an array read its elements by position.
ghost predicate HasSameElements<T>(items: seq<T>, other: seq<T>)
    ensures HasSameElements(items, other) ==> |items| == |other|
    ensures HasSameElements(items, other) ==> forall x | x in items :: x in other
    ensures HasSameElements(items, other) ==> forall x | x in other :: x in items
    ensures HasSameElements(items, other) ==> forall i {:trigger items[i]} | 0 <= i < |items| :: items[i] in other
    ensures HasSameElements(items, other) ==> forall i {:trigger other[i]} | 0 <= i < |other| :: other[i] in items
{
    SameElements(items, other);
    multiset(items) == multiset(other)
}

lemma SameElements<T>(items: seq<T>, other: seq<T>)
    ensures multiset(items) == multiset(other) ==> |items| == |other|
    ensures multiset(items) == multiset(other) ==> forall x | x in items :: x in other
    ensures multiset(items) == multiset(other) ==> forall x | x in other :: x in items
{
    assert |multiset(items)| == |items| && |multiset(other)| == |other|;
    assert forall x | x in items :: x in multiset(items);
    assert forall x | x in other :: x in multiset(other);
}

// Split: the parts of a text between separators. The bound on the number of parts is an axiom, as for the arrays that String.Split creates, whose elements are
// those of this sequence: a string has no identity that the translated code can observe.
function {:axiom} SplitText(text: t_ea6d3ad5882a4b9b, separator: char16): BoundedSeq<t_ea6d3ad5882a4b9b>
    ensures |SplitText(text, separator)| == |SplitPieces(text.Value, separator)|
    ensures forall i {:trigger SplitText(text, separator)[i]} | 0 <= i < |SplitText(text, separator)| :: SplitText(text, separator)[i].Value == SplitPieces(text.Value, separator)[i]

// Succeeds and IsSafeCall: the result of a call, and whether it returns without an exception, for a method given by a number and for its arguments. Nothing is
// known of them, except that the same arguments give the same value.
predicate {:axiom} CallResult<A>(number: int, arguments: A)

predicate {:axiom} IsSafeCall<A>(number: int, arguments: A)
