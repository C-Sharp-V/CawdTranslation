// System.Double and System.Single: the floating-point types of C#, as specified in the Floating Point section of the translation library specification.
// A value is finite, an infinity or NaN. Negative zero is not represented: -0.0 is Finite(0.0), and no supported operation can show the sign of a zero.
// The rounding of a finite result is opaque, and Dafny knows only properties that are true of IEEE 754 rounding, so that what it proves holds for the C#
// code: the verification is sound but incomplete.

// The values of float and double. The members of System.Double and System.Single are declared in this datatype.
datatype FloatValue = Finite(v: real) | PosInf | NegInf | NaN
{
    // System.Double.IsNaN(System.Double).
    static predicate m_345d07051e1d337b(d: float64)
    {
        d.NaN?
    }

    // System.Double.IsFinite(System.Double).
    static predicate m_38ed198086bde18b(d: float64)
    {
        d.Finite?
    }

    // System.Double.IsInfinity(System.Double).
    static predicate m_6af3a941c344abc2(d: float64)
    {
        d.PosInf? || d.NegInf?
    }

    // System.Double.IsPositiveInfinity(System.Double).
    static predicate m_fc1fcb68de2a2d20(d: float64)
    {
        d.PosInf?
    }

    // System.Double.IsNegativeInfinity(System.Double).
    static predicate m_cbaa466dcfb66195(d: float64)
    {
        d.NegInf?
    }

    // System.Double.IsNormal(System.Double): a finite value that is not zero, at least 2^-1022 in absolute value.
    static predicate m_6d7e9411a0734b3d(d: float64)
    {
        d.Finite? && d.v != 0.0 && RealAbs(d.v) >= BinaryValue(1, -1022)
    }

    // System.Double.IsSubnormal(System.Double): a finite value that is not zero, below 2^-1022 in absolute value.
    static predicate m_fa41075c4e35989e(d: float64)
    {
        d.Finite? && d.v != 0.0 && RealAbs(d.v) < BinaryValue(1, -1022)
    }

    // System.Double.Equals(System.Double): Dafny's ==, for which NaN is equal to itself, as .NET specifies.
    predicate m_6a8b30531d4f3e80(obj: float64)
    {
        this == obj
    }

    // System.Double.CompareTo(System.Double): NaN is below every other value, and equal to itself.
    function m_c43c1dd54d49f91d(value: float64): int32
    {
        if this == value then 0
        else if this.NaN? then -1
        else if value.NaN? then 1
        else if FloatLess(this, value) then -1
        else 1
    }

    // System.Single.IsNaN(System.Single).
    static predicate m_63fa291765823cf1(d: float32)
    {
        d.NaN?
    }

    // System.Single.IsFinite(System.Single).
    static predicate m_76c1a8ec981544d3(d: float32)
    {
        d.Finite?
    }

    // System.Single.IsInfinity(System.Single).
    static predicate m_a73dc45e8e73e932(d: float32)
    {
        d.PosInf? || d.NegInf?
    }

    // System.Single.IsPositiveInfinity(System.Single).
    static predicate m_313c562c105c23fd(d: float32)
    {
        d.PosInf?
    }

    // System.Single.IsNegativeInfinity(System.Single).
    static predicate m_fe9f552705fb793e(d: float32)
    {
        d.NegInf?
    }

    // System.Single.IsNormal(System.Single): a finite value that is not zero, at least 2^-126 in absolute value.
    static predicate m_828edebae0ed4c41(d: float32)
    {
        d.Finite? && d.v != 0.0 && RealAbs(d.v) >= BinaryValue(1, -126)
    }

    // System.Single.IsSubnormal(System.Single): a finite value that is not zero, below 2^-126 in absolute value.
    static predicate m_eb5dd09849f9204d(d: float32)
    {
        d.Finite? && d.v != 0.0 && RealAbs(d.v) < BinaryValue(1, -126)
    }

    // System.Single.Equals(System.Single): Dafny's ==, for which NaN is equal to itself, as .NET specifies.
    predicate m_13ed311556508cf6(obj: float32)
    {
        this == obj
    }

    // System.Single.CompareTo(System.Single): NaN is below every other value, and equal to itself.
    function m_4268aaddcc633525(value: float32): int32
    {
        if this == value then 0
        else if this.NaN? then -1
        else if value.NaN? then 1
        else if FloatLess(this, value) then -1
        else 1
    }
}

// The signs of an exact square, given as a product s so that Dafny doesn't have to compare products, and of an exact quotient.
lemma SquareIsNotNegative(x: real, y: real, s: real)
    requires s == x * y
    ensures x == y ==> s >= 0.0
{
}

lemma QuotientIsNotNegative(x: real, y: real)
    requires x >= 0.0 && y > 0.0
    ensures x / y >= 0.0
{
}

function RealAbs(x: real): real
{
    if x < 0.0 then -x else x
}

// Whether t is on the same side of r as s.
predicate IsSameSide(r: real, s: real, t: real)
{
    (r <= s ==> r <= t) && (s <= r ==> t <= r)
}

// The sign of a value that is not NaN, with 0 for zero.
function Sign(x: FloatValue): int
    requires !x.NaN?
{
    match x
    case Finite(v) => if v > 0.0 then 1 else if v < 0.0 then -1 else 0
    case PosInf => 1
    case NegInf => -1
}

// 2^k, which Dafny computes on literals.
function Pow2(k: nat): nat
    requires k < 64 * 17
{
    Pow2Small(k % 64) * Pow2Large(k / 64)
}

// 2^k for k < 64.
function Pow2Small(k: nat): nat
    requires k < 64
{
    match k
    case 0 => 1
    case 1 => 2
    case 2 => 4
    case 3 => 8
    case 4 => 16
    case 5 => 32
    case 6 => 64
    case 7 => 128
    case 8 => 256
    case 9 => 512
    case 10 => 1024
    case 11 => 2048
    case 12 => 4096
    case 13 => 8192
    case 14 => 16384
    case 15 => 32768
    case 16 => 65536
    case 17 => 131072
    case 18 => 262144
    case 19 => 524288
    case 20 => 1048576
    case 21 => 2097152
    case 22 => 4194304
    case 23 => 8388608
    case 24 => 16777216
    case 25 => 33554432
    case 26 => 67108864
    case 27 => 134217728
    case 28 => 268435456
    case 29 => 536870912
    case 30 => 1073741824
    case 31 => 2147483648
    case 32 => 4294967296
    case 33 => 8589934592
    case 34 => 17179869184
    case 35 => 34359738368
    case 36 => 68719476736
    case 37 => 137438953472
    case 38 => 274877906944
    case 39 => 549755813888
    case 40 => 1099511627776
    case 41 => 2199023255552
    case 42 => 4398046511104
    case 43 => 8796093022208
    case 44 => 17592186044416
    case 45 => 35184372088832
    case 46 => 70368744177664
    case 47 => 140737488355328
    case 48 => 281474976710656
    case 49 => 562949953421312
    case 50 => 1125899906842624
    case 51 => 2251799813685248
    case 52 => 4503599627370496
    case 53 => 9007199254740992
    case 54 => 18014398509481984
    case 55 => 36028797018963968
    case 56 => 72057594037927936
    case 57 => 144115188075855872
    case 58 => 288230376151711744
    case 59 => 576460752303423488
    case 60 => 1152921504606846976
    case 61 => 2305843009213693952
    case 62 => 4611686018427387904
    case 63 => 9223372036854775808
}

// 2^(64 * j) for j < 17.
function Pow2Large(j: nat): nat
    requires j < 17
{
    match j
    case 0 => 1
    case 1 => 18446744073709551616
    case 2 => 340282366920938463463374607431768211456
    case 3 => 6277101735386680763835789423207666416102355444464034512896
    case 4 => 115792089237316195423570985008687907853269984665640564039457584007913129639936
    case 5 => 2135987035920910082395021706169552114602704522356652769947041607822219725780640550022962086936576
    case 6 => 39402006196394479212279040100143613805079739270465446667948293404245721771497210611414266254884915640806627990306816
    case 7 => 726838724295606890549323807888004534353641360687318060281490199180639288113397923326191050713763565560762521606266177933534601628614656
    case 8 => 13407807929942597099574024998205846127479365820592393377723561443721764030073546976801874298166903427690031858186486050853753882811946569946433649006084096
    case 9 => 247330401473104534060502521019647190035131349101211839914063056092897225106531867170316401061243044989597671426016139339351365034306751209967546155101893167916606772148699136
    case 10 => 4562440617622195218641171605700291324893228507248559930579192517899275167208677386505912811317371399778642309573594407310688704721375437998252661319722214188251994674360264950082874192246603776
    case 11 => 84162174424773976115855838126082058648805436845170781751972494449099714468753293153818664580441415219631727501698851483408310916002940861810045036330430093599283578738055113571066620126149163476340692027772502016
    case 12 => 1552518092300708935148979488462502555256886017116696611139052038026050952686376886330878408828646477950487730697131073206171580044114814391444287275041181139204454976020849905550265285631598444825262999193716468750892846853816057856
    case 13 => 28638903918474961204418783933674838490721739172170652529441449702311064005352904159345284265824628375429359509218999720074396860757073376700445026041564579620512874307979212102266801261478978776245040008231745247475930553606737583615358787106474295296
    case 14 => 528294531135665246352339784916516606518847326036121522127960709026673902556724859474417255887657187894674394993257128678882347559502685537250538978462939576908386683999005084168731517676426441053024232908211188404148028292751561738838396898767036476489538580897737998336
    case 15 => 9745314011399999080353382387875188310876226857595007526867906457212948690766426102465615065882010259225304916231408668183459169865203094046577987296312653419531277699956473029870789655490053648352799593479218378873685597925394874945746363615468965612827738803104277547081828589991914110976
    case 16 => 179769313486231590772930519078902473361797697894230657273430081157732675805500963132708477322407536021120113879871393357658789768814416622492847430639474124377767893424865485276302219601246094119453082952085005768838150682342462881473913110540827237163350510684586298239947245938479716304835356329624224137216
}

// m * 2^k.
function BinaryValue(m: int, k: int): real
    requires -64 * 17 < k < 64 * 17
{
    if k >= 0 then m as real * Pow2(k) as real else m as real / Pow2(-k) as real
}

// R9: a value representable as a float is representable as a double.
lemma {:axiom} SingleIsDouble(x: real)
    requires IsRepresentable32(x)
    ensures IsRepresentable64(x)

// The comparison operators, which are false if an operand is NaN, and the IEEE 754 equality, for which NaN is not equal to itself. They apply to both
// float and double. Dafny's == on FloatValue is the equality of Equals, for which NaN is equal to itself.
predicate FloatLess(x: FloatValue, y: FloatValue)
{
    !x.NaN? && !y.NaN? && x != y &&
    (x.NegInf? || y.PosInf? || (x.Finite? && y.Finite? && x.v < y.v))
}

predicate FloatLessOrEqual(x: FloatValue, y: FloatValue)
{
    FloatLess(x, y) || FloatEqual(x, y)
}

predicate FloatGreater(x: FloatValue, y: FloatValue)
{
    FloatLess(y, x)
}

predicate FloatGreaterOrEqual(x: FloatValue, y: FloatValue)
{
    FloatLessOrEqual(y, x)
}

predicate FloatEqual(x: FloatValue, y: FloatValue)
{
    !x.NaN? && !y.NaN? && x == y
}

predicate FloatNotEqual(x: FloatValue, y: FloatValue)
{
    !FloatEqual(x, y)
}

// The conversion of a float to a double: exact, by R9.
function Float32ToFloat64(x: float32): float64
{
    if x.Finite? then SingleIsDouble(x.v); x else x
}

// The conversion of a double to a float: rounded. The special values are kept.
function Float64ToFloat32(x: float64): float32
{
    if x.Finite? then Round32(x.v) else x
}

// The value of a finite float or double, truncated toward zero, for the conversions to integer types. The translation library checks that it is in the
// range of the target type.
function FloatTruncate(x: FloatValue): int
    requires x.Finite?
{
    if x.v >= 0.0 then x.v.Floor else -((-x.v).Floor)
}

// The saturating conversion of .NET 9 and later, for a cast in an unchecked expression: 0 for NaN, and the bounds of the target type for the infinities
// and for the values out of its range.
function Saturate(x: FloatValue, min: int, max: int): (result: int)
    requires min <= 0 <= max
    ensures min <= result <= max
{
    if x.NaN? then 0
    else if x.NegInf? then min
    else if x.PosInf? then max
    else
        var Value := FloatTruncate(x);
        if Value < min then min else if Value > max then max else Value
}

// The conversion to a type of 8 or 16 bits, or to char: .NET saturates to int, then keeps the low bits, as the CLI instructions conv.i1, conv.u1,
// conv.i2 and conv.u2 do. For example, 128.0 gives -128 as sbyte and positive infinity gives -1.
function SaturateInt32(x: FloatValue): int
{
    Saturate(x, -2147483648, 2147483647)
}

function WrapUnsigned(n: int, modulus: int): (result: int)
    requires modulus > 0
    ensures 0 <= result < modulus
{
    n % modulus
}

function WrapSigned(n: int, modulus: int): (result: int)
    requires modulus > 0 && modulus % 2 == 0
    ensures -(modulus / 2) <= result < modulus / 2
{
    var Low := n % modulus;
    if Low >= modulus / 2 then Low - modulus else Low
}

function Saturate64_int8(x: float64): int8
{
    WrapSigned(SaturateInt32(x), 256) as int8
}

function Saturate32_int8(x: float32): int8
{
    WrapSigned(SaturateInt32(x), 256) as int8
}

function Saturate64_uint8(x: float64): uint8
{
    WrapUnsigned(SaturateInt32(x), 256) as uint8
}

function Saturate32_uint8(x: float32): uint8
{
    WrapUnsigned(SaturateInt32(x), 256) as uint8
}

function Saturate64_int16(x: float64): int16
{
    WrapSigned(SaturateInt32(x), 65536) as int16
}

function Saturate32_int16(x: float32): int16
{
    WrapSigned(SaturateInt32(x), 65536) as int16
}

function Saturate64_uint16(x: float64): uint16
{
    WrapUnsigned(SaturateInt32(x), 65536) as uint16
}

function Saturate32_uint16(x: float32): uint16
{
    WrapUnsigned(SaturateInt32(x), 65536) as uint16
}

function Saturate64_int32(x: float64): int32
{
    Saturate(x, -2147483648, 2147483647) as int32
}

function Saturate32_int32(x: float32): int32
{
    Saturate(x, -2147483648, 2147483647) as int32
}

function Saturate64_uint32(x: float64): uint32
{
    Saturate(x, 0, 4294967295) as uint32
}

function Saturate32_uint32(x: float32): uint32
{
    Saturate(x, 0, 4294967295) as uint32
}

function Saturate64_int64(x: float64): int64
{
    Saturate(x, -9223372036854775808, 9223372036854775807) as int64
}

function Saturate32_int64(x: float32): int64
{
    Saturate(x, -9223372036854775808, 9223372036854775807) as int64
}

function Saturate64_uint64(x: float64): uint64
{
    Saturate(x, 0, 18446744073709551615) as uint64
}

function Saturate32_uint64(x: float32): uint64
{
    Saturate(x, 0, 18446744073709551615) as uint64
}

function Saturate64_char16(x: float64): char16
{
    WrapUnsigned(SaturateInt32(x), 65536) as char16
}

function Saturate32_char16(x: float32): char16
{
    WrapUnsigned(SaturateInt32(x), 65536) as char16
}

// ---------------------------------------------------------------------------------------------------------------------------------------------------
// double (float64)
// ---------------------------------------------------------------------------------------------------------------------------------------------------

// Whether a real is exactly the value of a double. The predicate is opaque: Dafny knows only the properties stated below, each of which is true of
// IEEE 754 binary64.
predicate {:axiom} IsRepresentable64(x: real)

// The values of double: a finite value is always representable, so that the properties of the rounding can be applied to it.
type float64 = x: FloatValue | x.Finite? ==> IsRepresentable64(x.v) witness NaN

// The overflow threshold: half a unit in the last place above the largest finite double. A value at the threshold rounds to an infinity, since the
// last bit of the significand of the largest value is 1.
const Overflow64: real := 179769313486231580793728971405303415079934132710037826936173778980444968292764750946649017977587207096330286416692887910946555547851940402630657488671505820681908902000708383676273854845817711531764475730270069855571366959622842914819860834936475292719074168444365510704342711559699508093042880177904174497792.0

// The IEEE 754 rounding to nearest, ties to even. R1: a value at or above the threshold overflows to an infinity. R2: a representable value is unchanged.
// R6: the error is bounded by the unit roundoff, 2^-53, relative to the value, and by half of the smallest positive value, 2^-1075, for the
// subnormal numbers.
function {:axiom} Round64(x: real): float64
    ensures x >= Overflow64 ==> Round64(x) == PosInf
    ensures x <= -Overflow64 ==> Round64(x) == NegInf
    ensures -Overflow64 < x < Overflow64 ==> Round64(x).Finite?
    ensures IsRepresentable64(x) ==> Round64(x) == Finite(x)
    ensures Round64(x).Finite? ==> RealAbs(Round64(x).v - x) <= RealAbs(x) / 9007199254740992.0 + 1.0 / 404804506614621236704990693437834614099113299528284236713802716054860679135990693783920767402874248990374155728633623822779617474771586953734026799881477019843034848553132722728933815484186432682479535356945490137124014966849385397236206711298319112681620113024717539104666829230461005064372655017292012526615415482186989568.0

// R4: the rounding is symmetric.
lemma {:axiom} RoundIsSymmetric64(x: real)
    ensures Round64(-x) == Negate64(Round64(x))

// R5: the rounding preserves order. It is a lemma without trigger, which the operators call, so that Dafny doesn't instantiate it for every pair of values.
lemma {:axiom} RoundIsMonotonic64(x: real, y: real)
    requires x <= y
    requires Round64(x).Finite? && Round64(y).Finite?
    ensures Round64(x).v <= Round64(y).v

// R7: the integral parts of a representable value are representable.
lemma {:axiom} IntegralPartsAreRepresentable64(x: real)
    requires IsRepresentable64(x)
    ensures IsRepresentable64(x.Floor as real)
    ensures IsRepresentable64(-((-x).Floor) as real)

// R8: the negation of a representable value is representable.
lemma {:axiom} NegationIsRepresentable64(x: real)
    requires IsRepresentable64(x)
    ensures IsRepresentable64(-x)

// R10: m * 2^k is representable if |m| < 2^53 and -1074 <= k <= 971. These are the finite values of the type, whose
// significand has 53 bits.
lemma {:axiom} BinaryValueIsRepresentable64(m: int, k: int)
    requires -0x20_0000_0000_0000 < m < 0x20_0000_0000_0000
    requires -1074 <= k <= 971
    ensures IsRepresentable64(BinaryValue(m, k))

// R3: every integer n with |n| <= 2^53 is representable. It follows from R10.
lemma IntegerIsRepresentable64(n: int)
    requires -0x20_0000_0000_0000 <= n <= 0x20_0000_0000_0000
    ensures IsRepresentable64(n as real)
{
    if n == 0x20_0000_0000_0000 {
        BinaryValueIsRepresentable64(1, 53);
        assert BinaryValue(1, 53) == n as real;
    } else if n == -0x20_0000_0000_0000 {
        BinaryValueIsRepresentable64(-1, 53);
        assert BinaryValue(-1, 53) == n as real;
    } else {
        BinaryValueIsRepresentable64(n, 0);
    }
}

// The rounded value of an exact result s is on the same side of a representable value r as s, if it is finite. It follows from R5 and R2.
lemma RoundingKeepsSide64(r: real, s: real)
    requires IsRepresentable64(r)
    ensures Round64(s).Finite? ==> IsSameSide(r, s, Round64(s).v)
{
    if Round64(s).Finite? {
        assert Round64(r) == Finite(r);
        if r <= s { RoundIsMonotonic64(r, s); }
        if s <= r { RoundIsMonotonic64(s, r); }
    }
}

// The rounded value of an exact result has its sign, or is zero.
lemma RoundingKeepsSign64(s: real)
    ensures s >= 0.0 ==> FloatGreaterOrEqual(Round64(s), Finite(0.0))
    ensures s <= 0.0 ==> FloatLessOrEqual(Round64(s), Finite(0.0))
{
    IntegerIsRepresentable64(0);
    RoundingKeepsSide64(0.0, s);
}

// A double literal: the exact value v = m * 2^k of a double, which Dafny checks on the literals that the translation library writes.
function Literal64(v: real, m: int, k: int): float64
    requires -0x20_0000_0000_0000 < m < 0x20_0000_0000_0000
    requires -1074 <= k <= 971
    requires v == BinaryValue(m, k)
{
    BinaryValueIsRepresentable64(m, k);
    Finite(v)
}

// The rounding of an exact result, with the side of each operand and the sign of the result.
function Rounded64(s: real, a: real, b: real): (result: float64)
    requires IsRepresentable64(a) && IsRepresentable64(b)
    ensures result == Round64(s)
    ensures result.Finite? ==> IsSameSide(a, s, result.v) && IsSameSide(b, s, result.v)
    ensures s >= 0.0 ==> FloatGreaterOrEqual(result, Finite(0.0))
    ensures s <= 0.0 ==> FloatLessOrEqual(result, Finite(0.0))
{
    RoundingKeepsSide64(a, s);
    RoundingKeepsSide64(b, s);
    RoundingKeepsSign64(s);
    Round64(s)
}

// Unary -: exact.
function Negate64(x: float64): float64
{
    match x
    case Finite(v) => NegationIsRepresentable64(v); Finite(-v)
    case PosInf => NegInf
    case NegInf => PosInf
    case NaN => NaN
}

// Math.Abs: exact.
function Abs64(x: float64): float64
{
    match x
    case Finite(v) => if v < 0.0 then Negate64(x) else x
    case PosInf => PosInf
    case NegInf => PosInf
    case NaN => NaN
}

// x + y, with the IEEE 754 result for the special values. A finite sum can overflow to an infinity.
function Add64(x: float64, y: float64): (result: float64)
    ensures x.Finite? && y.Finite? ==> result == Round64(x.v + y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v + y.v, result.v) && IsSameSide(y.v, x.v + y.v, result.v)
{
    if x.NaN? || y.NaN? then NaN
    else if x.PosInf? then (if y.NegInf? then NaN else PosInf)
    else if x.NegInf? then (if y.PosInf? then NaN else NegInf)
    else if y.PosInf? then PosInf
    else if y.NegInf? then NegInf
    else Rounded64(x.v + y.v, x.v, y.v)
}

// x - y, as x + (-y): the rounding to nearest is symmetric.
function Subtract64(x: float64, y: float64): (result: float64)
    ensures x.Finite? && y.Finite? ==> result == Round64(x.v - y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v - y.v, result.v) && IsSameSide(-y.v, x.v - y.v, result.v)
    ensures x.Finite? && y.Finite? && x.v >= y.v ==> FloatGreaterOrEqual(result, Finite(0.0))
    ensures x.Finite? && y.Finite? && x.v <= y.v ==> FloatLessOrEqual(result, Finite(0.0))
{
    if x.Finite? && y.Finite? then RoundingKeepsSign64(x.v - y.v); Add64(x, Negate64(y))
    else Add64(x, Negate64(y))
}

// x * y. An infinity times zero is NaN.
function Multiply64(x: float64, y: float64): (result: float64)
    ensures x.Finite? && y.Finite? ==> result == Round64(x.v * y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v * y.v, result.v) && IsSameSide(y.v, x.v * y.v, result.v)
    ensures x == y && !x.NaN? ==> FloatGreaterOrEqual(result, Finite(0.0))
{
    if x.NaN? || y.NaN? then NaN
    else if x.Finite? && y.Finite? then var s := x.v * y.v; SquareIsNotNegative(x.v, y.v, s); Rounded64(s, x.v, y.v)
    else if x == Finite(0.0) || y == Finite(0.0) then NaN
    else if Sign(x) * Sign(y) > 0 then PosInf
    else NegInf
}

// x / y. A division by zero is a verification error, as for integers: the model has no negative zero to give the sign of the infinity.
function Divide64(x: float64, y: float64): (result: float64)
    requires y != Finite(0.0)
    ensures x.Finite? && y.Finite? ==> result == Round64(x.v / y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v / y.v, result.v) && IsSameSide(y.v, x.v / y.v, result.v)
    ensures FloatGreaterOrEqual(x, Finite(0.0)) && FloatGreater(y, Finite(0.0)) && y.Finite? ==> FloatGreaterOrEqual(result, Finite(0.0))
{
    if x.NaN? || y.NaN? then NaN
    else if x.Finite? && y.Finite? && x.v >= 0.0 && y.v > 0.0 then QuotientIsNotNegative(x.v, y.v); Rounded64(x.v / y.v, x.v, y.v)
    else if x.Finite? && y.Finite? then Rounded64(x.v / y.v, x.v, y.v)
    else if x.Finite? then IntegerIsRepresentable64(0); Finite(0.0)
    else if !y.Finite? then NaN
    else if Sign(x) * Sign(y) > 0 then PosInf
    else NegInf
}

// The conversion of an integer: exact for |n| <= 2^53, by R3.
function IntegerToFloat64(n: int): (result: float64)
    ensures -0x20_0000_0000_0000 <= n <= 0x20_0000_0000_0000 ==> result == Finite(n as real)
    ensures result == Round64(n as real)
{
    if -0x20_0000_0000_0000 <= n <= 0x20_0000_0000_0000 then IntegerIsRepresentable64(n); Round64(n as real)
    else Round64(n as real)
}

// Math.Floor, Math.Ceiling, Math.Truncate and Math.Round: the special values are unchanged, and a finite value gives an integral value, representable
// by R7.
function Floor64(x: float64): float64
{
    if x.Finite? then IntegralPartsAreRepresentable64(x.v); Finite(x.v.Floor as real) else x
}

function Ceiling64(x: float64): float64
{
    if x.Finite? then IntegralPartsAreRepresentable64(x.v); Finite(-((-x.v).Floor) as real) else x
}

function Truncate64(x: float64): float64
{
    if x.Finite? && x.v < 0.0 then Ceiling64(x) else Floor64(x)
}

// Rounding to the nearest integer, ties to even.
function RoundToEven64(x: float64): float64
{
    if !x.Finite? then x
    else
        var Low := Floor64(x);
        var High := Ceiling64(x);
        var Fraction := x.v - Low.v;
        if Fraction < 0.5 then Low
        else if Fraction > 0.5 then High
        else if Low.v.Floor % 2 == 0 then Low
        else High
}

// ---------------------------------------------------------------------------------------------------------------------------------------------------
// float (float32)
// ---------------------------------------------------------------------------------------------------------------------------------------------------

// Whether a real is exactly the value of a float. The predicate is opaque: Dafny knows only the properties stated below, each of which is true of
// IEEE 754 binary32.
predicate {:axiom} IsRepresentable32(x: real)

// The values of float: a finite value is always representable, so that the properties of the rounding can be applied to it.
type float32 = x: FloatValue | x.Finite? ==> IsRepresentable32(x.v) witness NaN

// The overflow threshold: half a unit in the last place above the largest finite float. A value at the threshold rounds to an infinity, since the
// last bit of the significand of the largest value is 1.
const Overflow32: real := 340282356779733661637539395458142568448.0

// The IEEE 754 rounding to nearest, ties to even. R1: a value at or above the threshold overflows to an infinity. R2: a representable value is unchanged.
// R6: the error is bounded by the unit roundoff, 2^-24, relative to the value, and by half of the smallest positive value, 2^-150, for the
// subnormal numbers.
function {:axiom} Round32(x: real): float32
    ensures x >= Overflow32 ==> Round32(x) == PosInf
    ensures x <= -Overflow32 ==> Round32(x) == NegInf
    ensures -Overflow32 < x < Overflow32 ==> Round32(x).Finite?
    ensures IsRepresentable32(x) ==> Round32(x) == Finite(x)
    ensures Round32(x).Finite? ==> RealAbs(Round32(x).v - x) <= RealAbs(x) / 16777216.0 + 1.0 / 1427247692705959881058285969449495136382746624.0

// R4: the rounding is symmetric.
lemma {:axiom} RoundIsSymmetric32(x: real)
    ensures Round32(-x) == Negate32(Round32(x))

// R5: the rounding preserves order. It is a lemma without trigger, which the operators call, so that Dafny doesn't instantiate it for every pair of values.
lemma {:axiom} RoundIsMonotonic32(x: real, y: real)
    requires x <= y
    requires Round32(x).Finite? && Round32(y).Finite?
    ensures Round32(x).v <= Round32(y).v

// R7: the integral parts of a representable value are representable.
lemma {:axiom} IntegralPartsAreRepresentable32(x: real)
    requires IsRepresentable32(x)
    ensures IsRepresentable32(x.Floor as real)
    ensures IsRepresentable32(-((-x).Floor) as real)

// R8: the negation of a representable value is representable.
lemma {:axiom} NegationIsRepresentable32(x: real)
    requires IsRepresentable32(x)
    ensures IsRepresentable32(-x)

// R10: m * 2^k is representable if |m| < 2^24 and -149 <= k <= 104. These are the finite values of the type, whose
// significand has 24 bits.
lemma {:axiom} BinaryValueIsRepresentable32(m: int, k: int)
    requires -0x100_0000 < m < 0x100_0000
    requires -149 <= k <= 104
    ensures IsRepresentable32(BinaryValue(m, k))

// R3: every integer n with |n| <= 2^24 is representable. It follows from R10.
lemma IntegerIsRepresentable32(n: int)
    requires -0x100_0000 <= n <= 0x100_0000
    ensures IsRepresentable32(n as real)
{
    if n == 0x100_0000 {
        BinaryValueIsRepresentable32(1, 24);
        assert BinaryValue(1, 24) == n as real;
    } else if n == -0x100_0000 {
        BinaryValueIsRepresentable32(-1, 24);
        assert BinaryValue(-1, 24) == n as real;
    } else {
        BinaryValueIsRepresentable32(n, 0);
    }
}

// The rounded value of an exact result s is on the same side of a representable value r as s, if it is finite. It follows from R5 and R2.
lemma RoundingKeepsSide32(r: real, s: real)
    requires IsRepresentable32(r)
    ensures Round32(s).Finite? ==> IsSameSide(r, s, Round32(s).v)
{
    if Round32(s).Finite? {
        assert Round32(r) == Finite(r);
        if r <= s { RoundIsMonotonic32(r, s); }
        if s <= r { RoundIsMonotonic32(s, r); }
    }
}

// The rounded value of an exact result has its sign, or is zero.
lemma RoundingKeepsSign32(s: real)
    ensures s >= 0.0 ==> FloatGreaterOrEqual(Round32(s), Finite(0.0))
    ensures s <= 0.0 ==> FloatLessOrEqual(Round32(s), Finite(0.0))
{
    IntegerIsRepresentable32(0);
    RoundingKeepsSide32(0.0, s);
}

// A float literal: the exact value v = m * 2^k of a float, which Dafny checks on the literals that the translation library writes.
function Literal32(v: real, m: int, k: int): float32
    requires -0x100_0000 < m < 0x100_0000
    requires -149 <= k <= 104
    requires v == BinaryValue(m, k)
{
    BinaryValueIsRepresentable32(m, k);
    Finite(v)
}

// The rounding of an exact result, with the side of each operand and the sign of the result.
function Rounded32(s: real, a: real, b: real): (result: float32)
    requires IsRepresentable32(a) && IsRepresentable32(b)
    ensures result == Round32(s)
    ensures result.Finite? ==> IsSameSide(a, s, result.v) && IsSameSide(b, s, result.v)
    ensures s >= 0.0 ==> FloatGreaterOrEqual(result, Finite(0.0))
    ensures s <= 0.0 ==> FloatLessOrEqual(result, Finite(0.0))
{
    RoundingKeepsSide32(a, s);
    RoundingKeepsSide32(b, s);
    RoundingKeepsSign32(s);
    Round32(s)
}

// Unary -: exact.
function Negate32(x: float32): float32
{
    match x
    case Finite(v) => NegationIsRepresentable32(v); Finite(-v)
    case PosInf => NegInf
    case NegInf => PosInf
    case NaN => NaN
}

// Math.Abs: exact.
function Abs32(x: float32): float32
{
    match x
    case Finite(v) => if v < 0.0 then Negate32(x) else x
    case PosInf => PosInf
    case NegInf => PosInf
    case NaN => NaN
}

// x + y, with the IEEE 754 result for the special values. A finite sum can overflow to an infinity.
function Add32(x: float32, y: float32): (result: float32)
    ensures x.Finite? && y.Finite? ==> result == Round32(x.v + y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v + y.v, result.v) && IsSameSide(y.v, x.v + y.v, result.v)
{
    if x.NaN? || y.NaN? then NaN
    else if x.PosInf? then (if y.NegInf? then NaN else PosInf)
    else if x.NegInf? then (if y.PosInf? then NaN else NegInf)
    else if y.PosInf? then PosInf
    else if y.NegInf? then NegInf
    else Rounded32(x.v + y.v, x.v, y.v)
}

// x - y, as x + (-y): the rounding to nearest is symmetric.
function Subtract32(x: float32, y: float32): (result: float32)
    ensures x.Finite? && y.Finite? ==> result == Round32(x.v - y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v - y.v, result.v) && IsSameSide(-y.v, x.v - y.v, result.v)
    ensures x.Finite? && y.Finite? && x.v >= y.v ==> FloatGreaterOrEqual(result, Finite(0.0))
    ensures x.Finite? && y.Finite? && x.v <= y.v ==> FloatLessOrEqual(result, Finite(0.0))
{
    if x.Finite? && y.Finite? then RoundingKeepsSign32(x.v - y.v); Add32(x, Negate32(y))
    else Add32(x, Negate32(y))
}

// x * y. An infinity times zero is NaN.
function Multiply32(x: float32, y: float32): (result: float32)
    ensures x.Finite? && y.Finite? ==> result == Round32(x.v * y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v * y.v, result.v) && IsSameSide(y.v, x.v * y.v, result.v)
    ensures x == y && !x.NaN? ==> FloatGreaterOrEqual(result, Finite(0.0))
{
    if x.NaN? || y.NaN? then NaN
    else if x.Finite? && y.Finite? then var s := x.v * y.v; SquareIsNotNegative(x.v, y.v, s); Rounded32(s, x.v, y.v)
    else if x == Finite(0.0) || y == Finite(0.0) then NaN
    else if Sign(x) * Sign(y) > 0 then PosInf
    else NegInf
}

// x / y. A division by zero is a verification error, as for integers: the model has no negative zero to give the sign of the infinity.
function Divide32(x: float32, y: float32): (result: float32)
    requires y != Finite(0.0)
    ensures x.Finite? && y.Finite? ==> result == Round32(x.v / y.v)
    ensures x.Finite? && y.Finite? && result.Finite? ==> IsSameSide(x.v, x.v / y.v, result.v) && IsSameSide(y.v, x.v / y.v, result.v)
    ensures FloatGreaterOrEqual(x, Finite(0.0)) && FloatGreater(y, Finite(0.0)) && y.Finite? ==> FloatGreaterOrEqual(result, Finite(0.0))
{
    if x.NaN? || y.NaN? then NaN
    else if x.Finite? && y.Finite? && x.v >= 0.0 && y.v > 0.0 then QuotientIsNotNegative(x.v, y.v); Rounded32(x.v / y.v, x.v, y.v)
    else if x.Finite? && y.Finite? then Rounded32(x.v / y.v, x.v, y.v)
    else if x.Finite? then IntegerIsRepresentable32(0); Finite(0.0)
    else if !y.Finite? then NaN
    else if Sign(x) * Sign(y) > 0 then PosInf
    else NegInf
}

// The conversion of an integer: exact for |n| <= 2^24, by R3.
function IntegerToFloat32(n: int): (result: float32)
    ensures -0x100_0000 <= n <= 0x100_0000 ==> result == Finite(n as real)
    ensures result == Round32(n as real)
{
    if -0x100_0000 <= n <= 0x100_0000 then IntegerIsRepresentable32(n); Round32(n as real)
    else Round32(n as real)
}

// Math.Floor, Math.Ceiling, Math.Truncate and Math.Round: the special values are unchanged, and a finite value gives an integral value, representable
// by R7.
function Floor32(x: float32): float32
{
    if x.Finite? then IntegralPartsAreRepresentable32(x.v); Finite(x.v.Floor as real) else x
}

function Ceiling32(x: float32): float32
{
    if x.Finite? then IntegralPartsAreRepresentable32(x.v); Finite(-((-x.v).Floor) as real) else x
}

function Truncate32(x: float32): float32
{
    if x.Finite? && x.v < 0.0 then Ceiling32(x) else Floor32(x)
}

// Rounding to the nearest integer, ties to even.
function RoundToEven32(x: float32): float32
{
    if !x.Finite? then x
    else
        var Low := Floor32(x);
        var High := Ceiling32(x);
        var Fraction := x.v - Low.v;
        if Fraction < 0.5 then Low
        else if Fraction > 0.5 then High
        else if Low.v.Floor % 2 == 0 then Low
        else High
}

// System.Math: the members of float, double and decimal, as framework functions. Its other members are not declared.
trait t_e172ded62ac7fd57 extends object
{
    // Abs(System.Decimal).
    static function m_9924da029cf85414(value: decimal128): decimal128
    {
        if value as real < 0.0 then NegateDecimal(value) else value
    }

    // Min(System.Decimal,System.Decimal).
    static function m_433faa254287a6d6(val1: decimal128, val2: decimal128): decimal128
    {
        if val2 < val1 then val2 else val1
    }

    // Max(System.Decimal,System.Decimal).
    static function m_902129ffa0f55652(val1: decimal128, val2: decimal128): decimal128
    {
        if val1 < val2 then val2 else val1
    }

    // Sign(System.Decimal).
    static function m_13534e18655d39e7(value: decimal128): int32
    {
        if value as real > 0.0 then 1 else if value as real < 0.0 then -1 else 0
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

    // Abs(System.Double).
    static function m_3a46bac3e45870cc(value: float64): float64
    {
        Abs64(value)
    }

    // Min(System.Double,System.Double): NaN if an operand is NaN.
    static function m_c58d9cd29c52f402(val1: float64, val2: float64): float64
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val2, val1) then val2 else val1
    }

    // Max(System.Double,System.Double): NaN if an operand is NaN.
    static function m_224a11515c158fa4(val1: float64, val2: float64): float64
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val1, val2) then val2 else val1
    }

    // Sign(System.Double): ArithmeticException, for NaN, is a precondition.
    static function m_7e60d011a79d1cce(value: float64): int32
        requires !value.NaN?
    {
        Sign(value) as int32
    }

    // Floor(System.Double).
    static function m_0adc9adab1f4a21f(x: float64): float64
    {
        Floor64(x)
    }

    // Ceiling(System.Double).
    static function m_bfda04d4948818e4(x: float64): float64
    {
        Ceiling64(x)
    }

    // Truncate(System.Double).
    static function m_3fae5941c323fdb5(x: float64): float64
    {
        Truncate64(x)
    }

    // Round(System.Double): to the nearest integer, ties to even.
    static function m_04555e7873be8488(x: float64): float64
    {
        RoundToEven64(x)
    }

    // Abs(System.Single).
    static function m_76e5f3c202045761(value: float32): float32
    {
        Abs32(value)
    }

    // Min(System.Single,System.Single): NaN if an operand is NaN.
    static function m_f5e14871cbfd488c(val1: float32, val2: float32): float32
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val2, val1) then val2 else val1
    }

    // Max(System.Single,System.Single): NaN if an operand is NaN.
    static function m_058dbd85d1b928fd(val1: float32, val2: float32): float32
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val1, val2) then val2 else val1
    }

    // Sign(System.Single): ArithmeticException, for NaN, is a precondition.
    static function m_4be38e92aad0d513(value: float32): int32
        requires !value.NaN?
    {
        Sign(value) as int32
    }

    // <members of System.Math>
}

// System.MathF: the members of float and double, as framework functions. Its other members are not declared.
trait t_b1ff413619c7fa67 extends object
{
    // Abs(System.Single).
    static function m_76e5f3c202045761(value: float32): float32
    {
        Abs32(value)
    }

    // Min(System.Single,System.Single): NaN if an operand is NaN.
    static function m_f5e14871cbfd488c(val1: float32, val2: float32): float32
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val2, val1) then val2 else val1
    }

    // Max(System.Single,System.Single): NaN if an operand is NaN.
    static function m_058dbd85d1b928fd(val1: float32, val2: float32): float32
    {
        if val1.NaN? || val2.NaN? then NaN else if FloatLess(val1, val2) then val2 else val1
    }

    // Sign(System.Single): ArithmeticException, for NaN, is a precondition.
    static function m_4be38e92aad0d513(value: float32): int32
        requires !value.NaN?
    {
        Sign(value) as int32
    }

    // Floor(System.Single).
    static function m_724e763a67e22cf5(x: float32): float32
    {
        Floor32(x)
    }

    // Ceiling(System.Single).
    static function m_b928835988b052b8(x: float32): float32
    {
        Ceiling32(x)
    }

    // Truncate(System.Single).
    static function m_446e580577b2a8f0(x: float32): float32
    {
        Truncate32(x)
    }

    // Round(System.Single): to the nearest integer, ties to even.
    static function m_b51f643dc0326bcb(x: float32): float32
    {
        RoundToEven32(x)
    }

    // <members of System.MathF>
}
