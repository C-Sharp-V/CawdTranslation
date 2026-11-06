// The functions on sequences to which LINQ calls are translated (see the LINQ section of the translation library specification). None of them reads
// mutable state.

// The elements of s for which p is true, in order.
function LinqWhere<T>(s: seq<T>, p: T -> bool): seq<T>
    ensures |LinqWhere(s, p)| <= |s|
    ensures forall x :: x in LinqWhere(s, p) ==> x in s && p(x)
{
    if |s| == 0 then [] else (if p(s[0]) then [s[0]] else []) + LinqWhere(s[1..], p)
}

// The results of f on the elements of s, in order.
function LinqSelect<T, R>(s: seq<T>, f: T -> R): seq<R>
    ensures |LinqSelect(s, f)| == |s|
    ensures forall i :: 0 <= i < |s| ==> LinqSelect(s, f)[i] == f(s[i])
{
    seq(|s|, i requires 0 <= i < |s| => f(s[i]))
}

// The elements of s in reverse order.
function LinqReverse<T>(s: seq<T>): seq<T>
    ensures |LinqReverse(s)| == |s|
    ensures forall i :: 0 <= i < |s| ==> LinqReverse(s)[i] == s[|s| - 1 - i]
{
    seq(|s|, i requires 0 <= i < |s| => s[|s| - 1 - i])
}

// The count of Skip and Take, clamped to the length of the sequence, as these methods handle a count out of range.
function LinqClamp(n: int32, length: int): int
{
    if n < 0 then 0 else if n as int > length then length else n as int
}
