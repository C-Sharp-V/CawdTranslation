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

// The functions of Sum and MaxBy are recursive, with a fuel that lets Dafny evaluate them on the elements of a short collection, such as a
// collection expression.

// The sum of the elements of s, as an integer.
function {:fuel 5} LinqTotalInt32(s: seq<int32>): int
    ensures LinqNegativeInt32(s) <= LinqTotalInt32(s) <= LinqPositiveInt32(s)
{
    if |s| == 0 then 0 else s[0] as int + LinqTotalInt32(s[1..])
}

// The sum of the positive elements of s.
function {:fuel 5} LinqPositiveInt32(s: seq<int32>): int
    ensures LinqPositiveInt32(s) >= 0
{
    if |s| == 0 then 0 else (if s[0] > 0 then s[0] as int else 0) + LinqPositiveInt32(s[1..])
}

// The sum of the negative elements of s.
function {:fuel 5} LinqNegativeInt32(s: seq<int32>): int
    ensures LinqNegativeInt32(s) <= 0
{
    if |s| == 0 then 0 else (if s[0] < 0 then s[0] as int else 0) + LinqNegativeInt32(s[1..])
}

// Sum: OverflowException, when a partial sum is out of range, is a precondition. The order of the additions is not specified, since .NET can add the
// elements of an array or a list in several lanes: the sum of the positive elements and the sum of the negative elements are in range.
function LinqSumInt32(s: seq<int32>): int32
    requires LinqPositiveInt32(s) <= 0x7FFF_FFFF && LinqNegativeInt32(s) >= -0x8000_0000
{
    LinqTotalInt32(s) as int32
}

// MaxBy: the first element with the largest key. InvalidOperationException, for an empty sequence of a value type, is a precondition.
function {:fuel 5} LinqMaxByInt32<T>(s: seq<T>, k: T -> int32): T
    requires |s| > 0
    ensures LinqMaxByInt32(s, k) in s
    ensures forall x :: x in s ==> k(x) <= k(LinqMaxByInt32(s, k))
{
    if |s| == 1 then s[0] else var m := LinqMaxByInt32(s[1..], k); if k(m) > k(s[0]) then m else s[0]
}

// The sum of the elements of s, as an integer.
function {:fuel 5} LinqTotalInt64(s: seq<int64>): int
    ensures LinqNegativeInt64(s) <= LinqTotalInt64(s) <= LinqPositiveInt64(s)
{
    if |s| == 0 then 0 else s[0] as int + LinqTotalInt64(s[1..])
}

// The sum of the positive elements of s.
function {:fuel 5} LinqPositiveInt64(s: seq<int64>): int
    ensures LinqPositiveInt64(s) >= 0
{
    if |s| == 0 then 0 else (if s[0] > 0 then s[0] as int else 0) + LinqPositiveInt64(s[1..])
}

// The sum of the negative elements of s.
function {:fuel 5} LinqNegativeInt64(s: seq<int64>): int
    ensures LinqNegativeInt64(s) <= 0
{
    if |s| == 0 then 0 else (if s[0] < 0 then s[0] as int else 0) + LinqNegativeInt64(s[1..])
}

// Sum, as LinqSumInt32.
function LinqSumInt64(s: seq<int64>): int64
    requires LinqPositiveInt64(s) <= 0x7FFF_FFFF_FFFF_FFFF && LinqNegativeInt64(s) >= -0x8000_0000_0000_0000
{
    LinqTotalInt64(s) as int64
}

// MaxBy, as LinqMaxByInt32.
function {:fuel 5} LinqMaxByInt64<T>(s: seq<T>, k: T -> int64): T
    requires |s| > 0
    ensures LinqMaxByInt64(s, k) in s
    ensures forall x :: x in s ==> k(x) <= k(LinqMaxByInt64(s, k))
{
    if |s| == 1 then s[0] else var m := LinqMaxByInt64(s[1..], k); if k(m) > k(s[0]) then m else s[0]
}

// Aggregate: the elements of s folded from the left with f, from seed, as .NET does.
function {:fuel 5} LinqAggregate<T, A>(s: seq<T>, seed: A, f: (A, T) -> A): A
    decreases |s|
{
    if |s| == 0 then seed else LinqAggregate(s[1..], f(seed, s[0]), f)
}

// Aggregate without a seed: the first element is the seed. InvalidOperationException, for an empty sequence, is a precondition.
function LinqReduce<T>(s: seq<T>, f: (T, T) -> T): T
    requires |s| > 0
{
    LinqAggregate(s[1..], s[0], f)
}
