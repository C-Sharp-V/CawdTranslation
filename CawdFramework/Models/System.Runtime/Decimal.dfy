// The model of decimal: a subset of real, whose values are m / 10^s with |m| < 2^96 and 0 <= s <= 28. The definition of the values is not trusted, only the
// properties of the rounding are: they are true of the rounding of .NET, to nearest, ties to even, with the largest number of decimals that fits. The
// exceptions of .NET for an overflow and a division by zero are preconditions. Trailing zeros and negative zero are not represented (see the Decimal
// section of the framework specification).

// System.MidpointRounding: 0 is ToEven, and 1 is AwayFromZero.
newtype u_1cc31e908c1eb62f = int32

// System.Decimal. Its members are framework functions that read no mutable state.
newtype decimal128 = x: real | -79228162514264337593543950335.0 <= x <= 79228162514264337593543950335.0 && IsDecimal(x) witness (ZeroIsDecimal(); 0.0)
{
    // Equals(System.Decimal).
    function m_40f91680ee1d0356(value: decimal128): bool
    {
        this == value
    }

    // CompareTo(System.Decimal).
    function m_9017440455d15d32(value: decimal128): int32
    {
        if this < value then -1 else if this > value then 1 else 0
    }

    // Add(System.Decimal,System.Decimal): OverflowException is a precondition.
    static function m_614be69db0de081d(d1: decimal128, d2: decimal128): decimal128
        requires RealAbs(d1 as real + d2 as real) < DecimalOverflow
    {
        AddDecimal(d1, d2)
    }

    // Subtract(System.Decimal,System.Decimal): OverflowException is a precondition.
    static function m_32b0844695f215a3(d1: decimal128, d2: decimal128): decimal128
        requires RealAbs(d1 as real - d2 as real) < DecimalOverflow
    {
        SubtractDecimal(d1, d2)
    }

    // Multiply(System.Decimal,System.Decimal): OverflowException is a precondition.
    static function m_7de52fd8624a43d4(d1: decimal128, d2: decimal128): decimal128
        requires RealAbs(RealProduct(d1 as real, d2 as real)) < DecimalOverflow
    {
        MultiplyDecimal(d1, d2)
    }

    // Divide(System.Decimal,System.Decimal): DivideByZeroException and OverflowException are preconditions.
    static function m_1a62f0f617367286(d1: decimal128, d2: decimal128): decimal128
        requires d2 as real != 0.0
        requires RealAbs(d1 as real) < DecimalOverflow * RealAbs(d2 as real)
    {
        DivideDecimal(d1, d2)
    }

    // Negate(System.Decimal).
    static function m_0ccdae8dea6a84a4(d: decimal128): decimal128
    {
        NegateDecimal(d)
    }

    // Floor(System.Decimal).
    static function m_dc4732fdfa57a729(d: decimal128): decimal128
    {
        DecimalOfInteger(DecimalFloor(d))
    }

    // Ceiling(System.Decimal).
    static function m_95080604eea42e23(d: decimal128): decimal128
    {
        DecimalOfInteger(-DecimalFloor(NegateDecimal(d)))
    }

    // Truncate(System.Decimal).
    static function m_0de5cb1ed86987b6(d: decimal128): decimal128
    {
        DecimalOfInteger(DecimalTruncate(d))
    }

    // Round(System.Decimal): to the nearest integer, ties to even.
    static function m_6b79f544d673f697(d: decimal128): decimal128
    {
        RoundDecimalTo(d, 0, false)
    }

    // Round(System.Decimal,System.Int32): ArgumentOutOfRangeException is a precondition.
    static function m_40c8cd6725ae6491(d: decimal128, decimals: int32): decimal128
        requires 0 <= decimals <= 28
    {
        RoundDecimalTo(d, decimals as int, false)
    }

    // Round(System.Decimal,System.MidpointRounding): the other modes are not supported.
    static function m_4b10d22d447b5ba7(d: decimal128, mode: u_1cc31e908c1eb62f): decimal128
        requires mode == 0 || mode == 1
    {
        RoundDecimalTo(d, 0, mode == 1)
    }

    // Round(System.Decimal,System.Int32,System.MidpointRounding): the other modes are not supported.
    static function m_73c765825bb250ac(d: decimal128, decimals: int32, mode: u_1cc31e908c1eb62f): decimal128
        requires 0 <= decimals <= 28
        requires mode == 0 || mode == 1
    {
        RoundDecimalTo(d, decimals as int, mode == 1)
    }
}

// 10^s, which Dafny computes on literals.
function DecimalPower(s: int): (p: real)
    requires 0 <= s <= 28
    ensures p >= 1.0
{
    match s
    case 0 => 1.0
    case 1 => 10.0
    case 2 => 100.0
    case 3 => 1000.0
    case 4 => 10000.0
    case 5 => 100000.0
    case 6 => 1000000.0
    case 7 => 10000000.0
    case 8 => 100000000.0
    case 9 => 1000000000.0
    case 10 => 10000000000.0
    case 11 => 100000000000.0
    case 12 => 1000000000000.0
    case 13 => 10000000000000.0
    case 14 => 100000000000000.0
    case 15 => 1000000000000000.0
    case 16 => 10000000000000000.0
    case 17 => 100000000000000000.0
    case 18 => 1000000000000000000.0
    case 19 => 10000000000000000000.0
    case 20 => 100000000000000000000.0
    case 21 => 1000000000000000000000.0
    case 22 => 10000000000000000000000.0
    case 23 => 100000000000000000000000.0
    case 24 => 1000000000000000000000000.0
    case 25 => 10000000000000000000000000.0
    case 26 => 100000000000000000000000000.0
    case 27 => 1000000000000000000000000000.0
    case 28 => 10000000000000000000000000000.0
}

predicate IsIntegral(x: real)
{
    x.Floor as real == x
}

// Whether x has at most s decimals. The predicate is opaque: Dafny knows what the functions below state of it.
predicate {:opaque} HasDecimals(x: real, s: int)
    requires 0 <= s <= 28
{
    IsIntegral(x * DecimalPower(s))
}

// 2^96, the limit of m.
const DecimalLimit: real := 79228162514264337593543950336.0

// The overflow threshold, 2^96 - 1/2: a value at the threshold rounds to 2^96, which is even.
const DecimalOverflow: real := 79228162514264337593543950335.5

// The product of a calculation on decimal and of the helper Fits: a product of variables written in place is not recognized from one expression to another.
function RealProduct(x: real, y: real): real
{
    x * y
}

// The quotient of the helper Fits, whose postcondition gives the precondition of a division.
function RealQuotient(x: real, y: real): (result: real)
    requires y != 0.0
    ensures RealAbs(result) < DecimalOverflow ==> RealAbs(x) < DecimalOverflow * RealAbs(y)
{
    AbsoluteProduct(x / y, y);
    assert RealAbs(x / y) < DecimalOverflow ==> RealAbs(x) < DecimalOverflow * RealAbs(y) by
    {
        assert (x / y) * y == x;

        if RealAbs(x / y) < DecimalOverflow
        {
            ProductKeepsOrder(RealAbs(x / y), DecimalOverflow, RealAbs(y));
        }
    }
    x / y
}

lemma AbsoluteProduct(x: real, y: real)
    ensures RealAbs(x * y) == RealAbs(x) * RealAbs(y)
{
}

lemma ProductKeepsOrder(x: real, y: real, z: real)
    requires x < y && z > 0.0
    ensures x * z < y * z
{
}

// Whether a real is exactly the value of a decimal.
ghost predicate {:opaque} IsDecimal(x: real)
{
    exists s :: 0 <= s <= 28 && HasDecimals(x, s) && RealAbs(x) * DecimalPower(s) < DecimalLimit
}

lemma ZeroIsDecimal()
    ensures IsDecimal(0.0)
{
    reveal HasDecimals();
    assert IsIntegral(0.0 * DecimalPower(0));
    FitsDecimal(0.0, 0);
}

// D6: a value with at most s decimals, below 2^96 / 10^s, is a decimal.
lemma FitsDecimal(x: real, s: int)
    requires 0 <= s <= 28 && HasDecimals(x, s) && RealAbs(x) * DecimalPower(s) < DecimalLimit
    ensures IsDecimal(x) && RealAbs(x) <= DecimalLimit - 1.0
{
    var m := ScaledInteger(x, s);

    AbsOfProduct(x, DecimalPower(s));
    assert RealAbs(x) * DecimalPower(s) == RealAbs(m as real);
    assert -79228162514264337593543950336 < m < 79228162514264337593543950336;
    reveal IsDecimal();
}

// D1, D2 and D4: the rounding of .NET. A decimal is unchanged, and the error is at most half a unit of the last of the 28 decimals or, when fewer
// decimals fit, half a unit of the last one, which is at most 10 * |x| / 2^96.
function {:axiom} RoundDecimal(x: real): (result: decimal128)
    requires RealAbs(x) < DecimalOverflow
    ensures IsDecimal(x) ==> result as real == x
    ensures RealAbs(result as real - x) <= 0.00000000000000000000000000005 || RealAbs(result as real - x) <= RealAbs(x) * 5.0 / DecimalOverflow

// D3: the rounding preserves order. As for double, it is a lemma without trigger, which the operators call.
lemma {:axiom} DecimalRoundIsMonotonic(x: real, y: real)
    requires x <= y
    requires RealAbs(x) < DecimalOverflow && RealAbs(y) < DecimalOverflow
    ensures RoundDecimal(x) as real <= RoundDecimal(y) as real

lemma IntegralSum(a: real, b: real)
    requires IsIntegral(a) && IsIntegral(b)
    ensures IsIntegral(a + b) && IsIntegral(a - b)
{
    var i := a.Floor;
    var j := b.Floor;

    assert a + b == (i + j) as real;
    assert a - b == (i - j) as real;
    IntegerIsIntegral(i + j);
    IntegerIsIntegral(i - j);
}

lemma IntegerIsIntegral(n: int)
    ensures IsIntegral(n as real)
{
}

lemma AbsOfProduct(x: real, p: real)
    requires p >= 1.0
    ensures RealAbs(x * p) == RealAbs(x) * p
    ensures RealAbs(x) <= RealAbs(x) * p
{
}

// D5: a sum and a difference have no more decimals than their operands.
lemma SumHasDecimals(x: real, y: real, s: int)
    requires 0 <= s <= 28 && HasDecimals(x, s) && HasDecimals(y, s)
    ensures HasDecimals(x + y, s) && HasDecimals(x - y, s)
{
    reveal HasDecimals();
    IntegralSum(x * DecimalPower(s), y * DecimalPower(s));
    assert (x + y) * DecimalPower(s) == x * DecimalPower(s) + y * DecimalPower(s);
    assert (x - y) * DecimalPower(s) == x * DecimalPower(s) - y * DecimalPower(s);
}

// A number of decimals of x.
lemma DecimalCount(x: decimal128) returns (t: int)
    ensures 0 <= t <= 28 && HasDecimals(x as real, t) && RealAbs(x as real) * DecimalPower(t) < DecimalLimit
{
    assert IsDecimal(x as real);
    reveal IsDecimal();
    t :| 0 <= t <= 28 && HasDecimals(x as real, t) && RealAbs(x as real) * DecimalPower(t) < DecimalLimit;
}

// x = m / 10^s, with the integer m.
lemma DecimalParts(x: decimal128) returns (m: int, s: int)
    ensures 0 <= s <= 28 && x as real * DecimalPower(s) == m as real
    ensures -79228162514264337593543950336 < m < 79228162514264337593543950336
{
    s := DecimalCount(x);
    m := ScaledInteger(x as real, s);
    AbsOfProduct(x as real, DecimalPower(s));
    assert RealAbs(m as real) < DecimalLimit;
}

lemma NegationIsDecimal(x: decimal128)
    ensures IsDecimal(-(x as real)) && RealAbs(-(x as real)) <= DecimalLimit - 1.0
{
    var m, s := DecimalParts(x);
    var v := x as real;

    assert -v * DecimalPower(s) == (-m) as real;
    IntegerIsIntegral(-m);
    reveal HasDecimals();
    AbsOfProduct(-v, DecimalPower(s));
    FitsDecimal(-v, s);
}

lemma IntegerIsDecimal(n: int)
    requires -79228162514264337593543950336 < n < 79228162514264337593543950336
    ensures IsDecimal(n as real) && HasDecimals(n as real, 0)
{
    reveal HasDecimals();
    assert n as real * DecimalPower(0) == n as real;
    FitsDecimal(n as real, 0);
}

// A rounded value is on the same side of a decimal as the exact value.
lemma DecimalRoundingKeepsSide(d: decimal128, x: real)
    requires RealAbs(x) < DecimalOverflow
    ensures IsSameSide(d as real, x, RoundDecimal(x) as real)
{
    if d as real <= x {
        DecimalRoundIsMonotonic(d as real, x);
    }

    if x <= d as real {
        DecimalRoundIsMonotonic(x, d as real);
    }
}

// A rounded value is not larger than a decimal that is not smaller than the exact value, in absolute value.
lemma DecimalRoundingKeepsBound(d: decimal128, x: real)
    requires RealAbs(x) < DecimalOverflow
    ensures RealAbs(x) <= RealAbs(d as real) ==> RealAbs(RoundDecimal(x) as real) <= RealAbs(d as real)
{
    DecimalRoundingKeepsSide(d, x);
    DecimalRoundingKeepsSide(NegateDecimal(d), x);
}

lemma ProductIsNotNegative(a: real, b: real)
    requires a >= 0.0 && b >= 0.0
    ensures a * b >= 0.0
{
}

lemma ProductIsPositive(a: real, b: real)
    requires a > 0.0 && b > 0.0
    ensures a * b > 0.0
{
}

lemma ProductBounds(x: real, y: real)
    ensures (x >= 0.0 && y >= 0.0) || (x <= 0.0 && y <= 0.0) ==> x * y >= 0.0
    ensures (x >= 0.0 && y <= 0.0) || (x <= 0.0 && y >= 0.0) ==> x * y <= 0.0
    ensures RealAbs(y) <= 1.0 ==> RealAbs(x * y) <= RealAbs(x)
    ensures RealAbs(x * y) == RealAbs(x) * RealAbs(y)
{
    if RealAbs(y) <= 1.0 {
        ProductIsNotNegative(RealAbs(x), 1.0 - RealAbs(y));
        assert RealAbs(x) - RealAbs(x) * RealAbs(y) == RealAbs(x) * (1.0 - RealAbs(y));
    }
}

// For x = q * y.
lemma FactorIsBelow(q: real, y: real, bound: real)
    requires RealAbs(q) * RealAbs(y) < bound * RealAbs(y)
    ensures RealAbs(q) < bound
{
    if RealAbs(q) >= bound {
        ProductIsNotNegative(RealAbs(q) - bound, RealAbs(y));
        assert (RealAbs(q) - bound) * RealAbs(y) == RealAbs(q) * RealAbs(y) - bound * RealAbs(y);
    }
}

lemma FactorIsSmaller(q: real, y: real)
    requires RealAbs(y) >= 1.0
    ensures RealAbs(q) <= RealAbs(q) * RealAbs(y)
{
    ProductIsNotNegative(RealAbs(q), RealAbs(y) - 1.0);
    assert RealAbs(q) * (RealAbs(y) - 1.0) == RealAbs(q) * RealAbs(y) - RealAbs(q);
}

lemma FactorSign(x: real, q: real, y: real)
    requires x == q * y && y != 0.0
    ensures (x >= 0.0 && y > 0.0) || (x <= 0.0 && y < 0.0) ==> q >= 0.0
    ensures (x >= 0.0 && y < 0.0) || (x <= 0.0 && y > 0.0) ==> q <= 0.0
{
    if q > 0.0 && y > 0.0 {
        ProductIsPositive(q, y);
    } else if q > 0.0 {
        ProductIsPositive(q, -y);
        assert q * -y == -x;
    } else if q < 0.0 && y > 0.0 {
        ProductIsPositive(-q, y);
        assert -q * y == -x;
    } else if q < 0.0 {
        ProductIsPositive(-q, -y);
        assert -q * -y == x;
    }
}

lemma QuotientBounds(x: real, y: real)
    requires y != 0.0 && RealAbs(x) < DecimalOverflow * RealAbs(y)
    ensures RealAbs(x / y) < DecimalOverflow
    ensures (x >= 0.0 && y > 0.0) || (x <= 0.0 && y < 0.0) ==> x / y >= 0.0
    ensures (x >= 0.0 && y < 0.0) || (x <= 0.0 && y > 0.0) ==> x / y <= 0.0
    ensures RealAbs(y) >= 1.0 ==> RealAbs(x / y) <= RealAbs(x)
{
    var q := x / y;

    assert x == q * y;
    ProductBounds(q, y);
    FactorIsBelow(q, y, DecimalOverflow);
    FactorSign(x, q, y);

    if RealAbs(y) >= 1.0 {
        FactorIsSmaller(q, y);
    }
}

// A constant v, with at most s decimals. Dafny checks the literals written by the translation library.
function LiteralDecimal(v: real, s: int): (result: decimal128)
    requires 0 <= s <= 28 && IsIntegral(v * DecimalPower(s)) && RealAbs(v) * DecimalPower(s) < DecimalLimit
    ensures result as real == v && HasDecimals(v, s)
{
    reveal HasDecimals();
    FitsDecimal(v, s);
    v as decimal128
}

function DecimalOfInteger(n: int): (result: decimal128)
    requires -79228162514264337593543950336 < n < 79228162514264337593543950336
    ensures result as real == n as real && HasDecimals(n as real, 0)
{
    IntegerIsDecimal(n);
    n as real as decimal128
}

function NegateDecimal(x: decimal128): (result: decimal128)
    ensures result as real == -(x as real)
{
    NegationIsDecimal(x);
    (-(x as real)) as decimal128
}

// The rounding of an exact result, with the side of each operand.
function RoundedDecimal(x: real, a: decimal128, b: decimal128): (result: decimal128)
    requires RealAbs(x) < DecimalOverflow
    ensures result == RoundDecimal(x)
    ensures IsSameSide(a as real, x, result as real) && IsSameSide(b as real, x, result as real)
{
    DecimalRoundingKeepsSide(a, x);
    DecimalRoundingKeepsSide(b, x);
    RoundDecimal(x)
}

// The sum of values with at most s decimals is exact, unless it is too large for s decimals.
lemma ExactSum(x: real, y: real, s: int)
    requires 0 <= s <= 28 && HasDecimals(x, s) && HasDecimals(y, s)
    ensures HasDecimals(x + y, s) && (RealAbs(x + y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x + y))
    ensures HasDecimals(x - y, s) && (RealAbs(x - y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x - y))
{
    SumHasDecimals(x, y, s);

    if RealAbs(x + y) * DecimalPower(s) < DecimalLimit {
        FitsDecimal(x + y, s);
    }

    if RealAbs(x - y) * DecimalPower(s) < DecimalLimit {
        FitsDecimal(x - y, s);
    }
}

// The same for any number of decimals.
lemma ExactSums(x: real, y: real)
    ensures forall s {:trigger HasDecimals(x, s)} {:trigger HasDecimals(y, s)} | 0 <= s <= 28 && HasDecimals(x, s) && HasDecimals(y, s) ::
                HasDecimals(x + y, s) && (RealAbs(x + y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x + y)) &&
                HasDecimals(x - y, s) && (RealAbs(x - y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x - y))
{
    forall s | 0 <= s <= 28 && HasDecimals(x, s) && HasDecimals(y, s)
        ensures HasDecimals(x + y, s) && (RealAbs(x + y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x + y))
        ensures HasDecimals(x - y, s) && (RealAbs(x - y) * DecimalPower(s) < DecimalLimit ==> IsDecimal(x - y))
    {
        ExactSum(x, y, s);
    }
}

function AddDecimal(x: decimal128, y: decimal128): (result: decimal128)
    requires RealAbs(x as real + y as real) < DecimalOverflow
    ensures result == RoundDecimal(x as real + y as real)
    ensures IsSameSide(x as real, x as real + y as real, result as real) && IsSameSide(y as real, x as real + y as real, result as real)
    ensures forall s {:trigger HasDecimals(x as real, s)} {:trigger HasDecimals(y as real, s)} | 0 <= s <= 28 && HasDecimals(x as real, s) && HasDecimals(y as real, s) ::
                HasDecimals(x as real + y as real, s) && (RealAbs(x as real + y as real) * DecimalPower(s) < DecimalLimit ==> result as real == x as real + y as real)
{
    ExactSums(x as real, y as real);
    RoundedDecimal(x as real + y as real, x, y)
}

function SubtractDecimal(x: decimal128, y: decimal128): (result: decimal128)
    requires RealAbs(x as real - y as real) < DecimalOverflow
    ensures result == RoundDecimal(x as real - y as real)
    ensures IsSameSide(x as real, x as real - y as real, result as real) && IsSameSide(-(y as real), x as real - y as real, result as real)
    ensures forall s {:trigger HasDecimals(x as real, s)} {:trigger HasDecimals(y as real, s)} | 0 <= s <= 28 && HasDecimals(x as real, s) && HasDecimals(y as real, s) ::
                HasDecimals(x as real - y as real, s) && (RealAbs(x as real - y as real) * DecimalPower(s) < DecimalLimit ==> result as real == x as real - y as real)
{
    ExactSums(x as real, y as real);
    RoundedDecimal(x as real - y as real, x, NegateDecimal(y))
}

function MultiplyDecimal(x: decimal128, y: decimal128): (result: decimal128)
    requires RealAbs(RealProduct(x as real, y as real)) < DecimalOverflow
    ensures result == RoundDecimal(x as real * y as real)
    ensures IsSameSide(x as real, x as real * y as real, result as real) && IsSameSide(y as real, x as real * y as real, result as real)
    ensures IsSameSide(0.0, x as real * y as real, result as real)
    ensures (x as real >= 0.0 && y as real >= 0.0) || (x as real <= 0.0 && y as real <= 0.0) ==> result as real >= 0.0
    ensures (x as real >= 0.0 && y as real <= 0.0) || (x as real <= 0.0 && y as real >= 0.0) ==> result as real <= 0.0
    ensures RealAbs(y as real) <= 1.0 ==> RealAbs(result as real) <= RealAbs(x as real)
    ensures RealAbs(x as real) <= 1.0 ==> RealAbs(result as real) <= RealAbs(y as real)
{
    ProductBounds(x as real, y as real);
    ProductBounds(y as real, x as real);
    DecimalRoundingKeepsBound(x, x as real * y as real);
    DecimalRoundingKeepsBound(y, x as real * y as real);
    DecimalRoundingKeepsSide(DecimalOfInteger(0), x as real * y as real);
    RoundedDecimal(x as real * y as real, x, y)
}

function DivideDecimal(x: decimal128, y: decimal128): (result: decimal128)
    requires y as real != 0.0
    requires RealAbs(x as real) < DecimalOverflow * RealAbs(y as real)
    ensures RealAbs(x as real / y as real) < DecimalOverflow && result == RoundDecimal(x as real / y as real)
    ensures IsSameSide(x as real, x as real / y as real, result as real) && IsSameSide(y as real, x as real / y as real, result as real)
    ensures IsSameSide(0.0, x as real / y as real, result as real)
    ensures (x as real >= 0.0 && y as real > 0.0) || (x as real <= 0.0 && y as real < 0.0) ==> result as real >= 0.0
    ensures (x as real >= 0.0 && y as real < 0.0) || (x as real <= 0.0 && y as real > 0.0) ==> result as real <= 0.0
    ensures RealAbs(y as real) >= 1.0 ==> RealAbs(result as real) <= RealAbs(x as real)
{
    QuotientBounds(x as real, y as real);
    DecimalRoundingKeepsBound(x, x as real / y as real);
    DecimalRoundingKeepsSide(DecimalOfInteger(0), x as real / y as real);
    RoundedDecimal(x as real / y as real, x, y)
}

function DecimalFloor(x: decimal128): (result: int)
    ensures -79228162514264337593543950336 < result < 79228162514264337593543950336
{
    (x as real).Floor
}

// The value truncated toward zero, for the conversions to integer types.
function DecimalTruncate(x: decimal128): (result: int)
    ensures -79228162514264337593543950336 < result < 79228162514264337593543950336
{
    if x as real >= 0.0 then DecimalFloor(x) else -DecimalFloor(NegateDecimal(x))
}

// The integer nearest to x, with a tie rounded to the even integer or away from zero.
function RoundToInteger(x: real, isAwayFromZero: bool): (result: int)
    ensures x - 0.5 <= result as real <= x + 0.5
    ensures IsIntegral(x) ==> result as real == x
{
    var f := x.Floor;
    var d := x - f as real;

    if d < 0.5 then f
    else if d > 0.5 then f + 1
    else if isAwayFromZero then (if x >= 0.0 then f + 1 else f)
    else if f % 2 == 0 then f
    else f + 1
}

lemma DecimalPowerIsMonotonic(s: int, t: int)
    requires 0 <= s < t <= 28
    ensures DecimalPower(t) >= 10.0 * DecimalPower(s)
    decreases t
{
    DecimalPowerStep(t - 1);

    if s < t - 1 {
        DecimalPowerIsMonotonic(s, t - 1);
    }
}

lemma DecimalPowerStep(s: int)
    requires 0 <= s < 28
    ensures DecimalPower(s + 1) == 10.0 * DecimalPower(s)
{
}

lemma TenTimes(x: real, p: real, q: real, m: int)
    requires q == 10.0 * p && x * p == m as real
    ensures x * q == (10 * m) as real
{
    assert x * q == 10.0 * (x * p);
}

lemma MoreDecimals(x: real, s: int, t: int)
    requires 0 <= s <= t <= 28 && HasDecimals(x, s)
    ensures HasDecimals(x, t)
    decreases t
{
    if s < t {
        MoreDecimals(x, s, t - 1);
        OneMoreDecimal(x, t - 1);
    }
}

// x = m / 10^s, with the integer m.
lemma ScaledInteger(x: real, s: int) returns (m: int)
    requires 0 <= s <= 28 && HasDecimals(x, s)
    ensures x * DecimalPower(s) == m as real
{
    reveal HasDecimals();
    m := (x * DecimalPower(s)).Floor;
}

lemma OneMoreDecimal(x: real, s: int)
    requires 0 <= s < 28 && HasDecimals(x, s)
    ensures HasDecimals(x, s + 1)
{
    var m := ScaledInteger(x, s);

    DecimalPowerStep(s);
    TenTimes(x, DecimalPower(s), DecimalPower(s + 1), m);
    IntegerHasDecimals(x, s + 1, 10 * m);
}

lemma IntegerHasDecimals(x: real, s: int, m: int)
    requires 0 <= s <= 28 && x * DecimalPower(s) == m as real
    ensures HasDecimals(x, s)
{
    IntegerIsIntegral(m);
    assert IsIntegral(x * DecimalPower(s));
    reveal HasDecimals();
}

// n / 10^s has at most s decimals.
lemma QuotientHasDecimals(n: int, s: int)
    requires 0 <= s <= 28
    ensures n as real / DecimalPower(s) * DecimalPower(s) == n as real
    ensures HasDecimals(n as real / DecimalPower(s), s)
{
    DivideThenMultiply(n as real, DecimalPower(s));
    IntegerHasDecimals(n as real / DecimalPower(s), s, n);
}

lemma DivideThenMultiply(a: real, p: real)
    requires p >= 1.0
    ensures a / p * p == a
{
}

// A decimal with more than s decimals has a digit after them, so that its first digits are at most a tenth of the limit.
lemma FirstDigitsAreBounded(x: decimal128, s: int)
    requires 0 <= s <= 28 && !HasDecimals(x as real, s)
    ensures RealAbs(x as real) * DecimalPower(s) <= DecimalLimit / 10.0
{
    var t := DecimalCount(x);

    if t <= s {
        MoreDecimals(x as real, t, s);
    }

    DecimalPowerIsMonotonic(s, t);
    ScaledBound(RealAbs(x as real), DecimalPower(s), DecimalPower(t));
}

// If x has at most s decimals, the rounded value is x.
lemma RoundedIsSame(x: decimal128, s: int, n: int)
    requires 0 <= s <= 28 && HasDecimals(x as real, s)
    requires IsIntegral(x as real * DecimalPower(s)) ==> n as real == x as real * DecimalPower(s)
    ensures n as real / DecimalPower(s) == x as real
{
    ScaledIsIntegral(x as real, s);
    QuotientHasDecimals(n, s);
    SameFactor(n as real / DecimalPower(s), x as real, DecimalPower(s));
}

lemma ScaledIsIntegral(x: real, s: int)
    requires 0 <= s <= 28 && HasDecimals(x, s)
    ensures IsIntegral(x * DecimalPower(s))
{
    reveal HasDecimals();
}

// If x has more than s decimals, the rounded value is a decimal, because x loses at least a digit.
lemma RoundedIsDecimal(x: decimal128, s: int, n: int)
    requires 0 <= s <= 28 && !HasDecimals(x as real, s)
    requires x as real * DecimalPower(s) - 0.5 <= n as real <= x as real * DecimalPower(s) + 0.5
    ensures IsDecimal(n as real / DecimalPower(s)) && RealAbs(n as real / DecimalPower(s)) <= DecimalLimit - 1.0
{
    FirstDigitsAreBounded(x, s);
    AbsOfProduct(x as real, DecimalPower(s));
    assert RealAbs(n as real) <= DecimalLimit / 10.0 + 0.5;
    QuotientHasDecimals(n, s);
    AbsOfProduct(n as real / DecimalPower(s), DecimalPower(s));
    FitsDecimal(n as real / DecimalPower(s), s);
}

// The value rounded to s decimals is a decimal: either x is unchanged, or it has more than s decimals.
lemma RoundedToDecimals(x: decimal128, s: int, n: int)
    requires 0 <= s <= 28
    requires x as real * DecimalPower(s) - 0.5 <= n as real <= x as real * DecimalPower(s) + 0.5
    requires IsIntegral(x as real * DecimalPower(s)) ==> n as real == x as real * DecimalPower(s)
    ensures IsDecimal(n as real / DecimalPower(s)) && RealAbs(n as real / DecimalPower(s)) <= DecimalLimit - 1.0 && HasDecimals(n as real / DecimalPower(s), s)
    ensures HasDecimals(x as real, s) <==> n as real / DecimalPower(s) == x as real
{
    QuotientHasDecimals(n, s);

    if HasDecimals(x as real, s) {
        RoundedIsSame(x, s, n);
    } else {
        RoundedIsDecimal(x, s, n);
    }
}

lemma SameFactor(a: real, b: real, p: real)
    requires p >= 1.0 && a * p == b * p
    ensures a == b
{
    if a < b {
        assert (b - a) * p > 0.0;
    } else if b < a {
        assert (a - b) * p > 0.0;
    }
}

lemma ScaledBound(v: real, p: real, q: real)
    requires v >= 0.0 && q >= 10.0 * p && v * q < DecimalLimit
    ensures v * p <= DecimalLimit / 10.0
{
    assert v * (10.0 * p) <= v * q;
}

// Round: exact, since the rounded value is always a decimal. The result is x if and only if x has at most s decimals: this is how C# code states it.
function RoundDecimalTo(x: decimal128, s: int, isAwayFromZero: bool): (result: decimal128)
    requires 0 <= s <= 28
    ensures result as real == RoundToInteger(x as real * DecimalPower(s), isAwayFromZero) as real / DecimalPower(s)
    ensures HasDecimals(result as real, s)
    ensures HasDecimals(x as real, s) <==> result == x
{
    var n := RoundToInteger(x as real * DecimalPower(s), isAwayFromZero);

    RoundedToDecimals(x, s, n);
    (n as real / DecimalPower(s)) as decimal128
}
