// Helpers of the models of the numeric and time structures. C# truncates an integer division toward zero, while Dafny's / and % on int are Euclidean.

function CsAbs(x: int): nat
{
    if x < 0 then -x else x
}

// The quotient of a C# integer division, truncated toward zero.
function CsDiv(x: int, y: int): int
    requires y != 0
    ensures CsAbs(CsDiv(x, y)) <= CsAbs(x)
{
    var Quotient := CsAbs(x) / CsAbs(y);
    assert Quotient <= CsAbs(x) by { DivisionIsSmaller(CsAbs(x), CsAbs(y)); }
    if (x < 0) == (y < 0) then Quotient else -Quotient
}

// The remainder of a C# integer division, which has the sign of the dividend.
function CsMod(x: int, y: int): int
    requires y != 0
    ensures CsAbs(CsMod(x, y)) < CsAbs(y)
    ensures x >= 0 ==> CsMod(x, y) >= 0
{
    var Remainder := CsAbs(x) % CsAbs(y);
    if x < 0 then -Remainder else Remainder
}

lemma DivisionIsSmaller(x: nat, y: nat)
    requires y > 0
    ensures x / y <= x
{
    var Quotient := x / y;
    assert y * Quotient + x % y == x;
    assert Quotient <= y * Quotient by { MultiplicationIsLarger(Quotient, y); }
}

lemma MultiplicationIsLarger(x: nat, y: nat)
    requires y > 0
    ensures x <= y * x
{
    assert y * x == x + (y - 1) * x;
}

predicate InInt64Range(x: int)
{
    -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000
}

