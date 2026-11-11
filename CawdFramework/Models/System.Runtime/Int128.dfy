// System.Int128 and System.UInt128: datatypes whose y_ constructor without fields is the default value, zero, and whose other constructor holds a value
// that is not zero, so that each value has one representation (see TimeTypes.dfy). Their arithmetic operators are unchecked: they wrap around, as in an
// unchecked C# context. DivideByZeroException and OverflowException, thrown by a division, are preconditions.

const Int128Min: int := -0x8000_0000_0000_0000_0000_0000_0000_0000
const Int128Limit: int := 0x8000_0000_0000_0000_0000_0000_0000_0000
const UInt128Limit: int := 0x1_0000_0000_0000_0000_0000_0000_0000_0000
const UInt64Limit: int := 0x1_0000_0000_0000_0000

type NonZeroInt128 = x: int | Int128Min <= x < Int128Limit && x != 0 witness 1
type NonZeroUInt128 = x: int | 0 < x < UInt128Limit witness 1

// System.Int128.
datatype x_ef67577ed85a6482 = y_ef67577ed85a6482 | Int128Value(Int128Integer: NonZeroInt128)
{
    // #ctor(System.UInt64,System.UInt64): the upper and lower 64 bits of the two's complement representation.
    static method n_0a5533c312add58c(upper: uint64, lower: uint64) returns (result: x_ef67577ed85a6482)
        ensures result == Int128Of(WrapInt128(upper as int * UInt64Limit + lower as int))
    {
        result := Int128Of(WrapInt128(upper as int * UInt64Limit + lower as int));
    }

    // get_Zero.
    static function m_60c3b239362f2fe6(): x_ef67577ed85a6482
    {
        y_ef67577ed85a6482
    }

    // get_One.
    static function m_6dbf3ef54471130d(): x_ef67577ed85a6482
    {
        Int128Of(1)
    }

    // get_MaxValue.
    static function m_e6567f56b0500a82(): x_ef67577ed85a6482
    {
        Int128Of(Int128Limit - 1)
    }

    // get_MinValue.
    static function m_5a7b1153664e0b42(): x_ef67577ed85a6482
    {
        Int128Of(Int128Min)
    }

    // op_Addition(System.Int128,System.Int128).
    static function m_e50c73c62b1692e7(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        Int128Of(WrapInt128(Int128IntegerOf(left) + Int128IntegerOf(right)))
    }

    // op_Subtraction(System.Int128,System.Int128).
    static function m_84e1dc43fa049ed7(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        Int128Of(WrapInt128(Int128IntegerOf(left) - Int128IntegerOf(right)))
    }

    // op_Multiply(System.Int128,System.Int128).
    static function m_417e1ae96bd17904(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        Int128Of(WrapInt128(Int128IntegerOf(left) * Int128IntegerOf(right)))
    }

    // op_Division(System.Int128,System.Int128).
    static function m_07770d6452e5334d(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): x_ef67577ed85a6482
        requires Int128IntegerOf(right) != 0
        requires Int128IntegerOf(left) != Int128Min || Int128IntegerOf(right) != -1
    {
        Int128Of(WrapInt128(CsDiv(Int128IntegerOf(left), Int128IntegerOf(right))))
    }

    // op_Modulus(System.Int128,System.Int128).
    static function m_057d01a178800cf9(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): x_ef67577ed85a6482
        requires Int128IntegerOf(right) != 0
        requires Int128IntegerOf(left) != Int128Min || Int128IntegerOf(right) != -1
    {
        Int128Of(WrapInt128(CsMod(Int128IntegerOf(left), Int128IntegerOf(right))))
    }

    // op_UnaryNegation(System.Int128).
    static function m_f714e6cf009b12e7(value: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        Int128Of(WrapInt128(-Int128IntegerOf(value)))
    }

    // op_Equality(System.Int128,System.Int128).
    static function m_0a3c046ff6e573d4(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        left == right
    }

    // op_Inequality(System.Int128,System.Int128).
    static function m_674b30c92a0d260f(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        left != right
    }

    // op_LessThan(System.Int128,System.Int128).
    static function m_e8b6e21bc4d21e40(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        Int128IntegerOf(left) < Int128IntegerOf(right)
    }

    // op_LessThanOrEqual(System.Int128,System.Int128).
    static function m_0f38c8142450fd3c(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        Int128IntegerOf(left) <= Int128IntegerOf(right)
    }

    // op_GreaterThan(System.Int128,System.Int128).
    static function m_5dd7eb3c74c393c8(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        Int128IntegerOf(left) > Int128IntegerOf(right)
    }

    // op_GreaterThanOrEqual(System.Int128,System.Int128).
    static function m_6656d3cdab55f15c(left: x_ef67577ed85a6482, right: x_ef67577ed85a6482): bool
    {
        Int128IntegerOf(left) >= Int128IntegerOf(right)
    }

    // op_Implicit(System.Int32)~System.Int128.
    static function m_ad02027d5c9d2072(value: int32): x_ef67577ed85a6482
    {
        Int128Of(value as int)
    }

    // op_Implicit(System.Int64)~System.Int128.
    static function m_cb3c9c11febd8c45(value: int64): x_ef67577ed85a6482
    {
        Int128Of(value as int)
    }

    // op_Implicit(System.UInt32)~System.Int128.
    static function m_e78d5fb2a514c575(value: uint32): x_ef67577ed85a6482
    {
        Int128Of(value as int)
    }

    // op_Implicit(System.UInt64)~System.Int128.
    static function m_9e77786dfb066680(value: uint64): x_ef67577ed85a6482
    {
        Int128Of(value as int)
    }

    // op_Explicit(System.Int128)~System.Int32: the low-order bits, as an unchecked conversion.
    static function m_e785a678bab8a8c1(value: x_ef67577ed85a6482): int32
    {
        Wrap_int32(Int128IntegerOf(value))
    }

    // op_Explicit(System.Int128)~System.Int64.
    static function m_22d3335fce0c34d5(value: x_ef67577ed85a6482): int64
    {
        Wrap_int64(Int128IntegerOf(value))
    }

    // Abs(System.Int128): OverflowException, thrown for MinValue, is a precondition.
    static function m_a7568a5a734bafbc(value: x_ef67577ed85a6482): x_ef67577ed85a6482
        requires Int128IntegerOf(value) != Int128Min
    {
        Int128Of(CsAbs(Int128IntegerOf(value)))
    }

    // Max(System.Int128,System.Int128).
    static function m_7e4f117b437f4edd(x: x_ef67577ed85a6482, y: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        if Int128IntegerOf(x) >= Int128IntegerOf(y) then x else y
    }

    // Min(System.Int128,System.Int128).
    static function m_cd0d49101560f12e(x: x_ef67577ed85a6482, y: x_ef67577ed85a6482): x_ef67577ed85a6482
    {
        if Int128IntegerOf(x) <= Int128IntegerOf(y) then x else y
    }

    // CompareTo(System.Int128).
    function m_6a95b7739befd465(value: x_ef67577ed85a6482): int32
    {
        CompareInts(Int128IntegerOf(this), Int128IntegerOf(value))
    }

    // Equals(System.Int128).
    function m_8eb8c59d2f898848(other: x_ef67577ed85a6482): bool
    {
        this == other
    }
}

function Int128Of(x: int): x_ef67577ed85a6482
    requires Int128Min <= x < Int128Limit
{
    if x == 0 then y_ef67577ed85a6482 else Int128Value(x)
}

function Int128IntegerOf(value: x_ef67577ed85a6482): int
    ensures Int128Min <= Int128IntegerOf(value) < Int128Limit
{
    if value.Int128Value? then value.Int128Integer else 0
}

function WrapInt128(x: int): int
    ensures Int128Min <= WrapInt128(x) < Int128Limit
{
    var Remainder := x % UInt128Limit;
    if Remainder < Int128Limit then Remainder else Remainder - UInt128Limit
}

// System.UInt128.
datatype x_d1e5e4d46c0a6691 = y_d1e5e4d46c0a6691 | UInt128Value(UInt128Integer: NonZeroUInt128)
{
    // #ctor(System.UInt64,System.UInt64): the upper and lower 64 bits.
    static method n_e9a41429b71c2de6(upper: uint64, lower: uint64) returns (result: x_d1e5e4d46c0a6691)
        ensures result == UInt128Of(upper as int * UInt64Limit + lower as int)
    {
        result := UInt128Of(upper as int * UInt64Limit + lower as int);
    }

    // get_Zero.
    static function m_60c3b239362f2fe6(): x_d1e5e4d46c0a6691
    {
        y_d1e5e4d46c0a6691
    }

    // get_One.
    static function m_6dbf3ef54471130d(): x_d1e5e4d46c0a6691
    {
        UInt128Of(1)
    }

    // get_MaxValue.
    static function m_e6567f56b0500a82(): x_d1e5e4d46c0a6691
    {
        UInt128Of(UInt128Limit - 1)
    }

    // get_MinValue.
    static function m_5a7b1153664e0b42(): x_d1e5e4d46c0a6691
    {
        y_d1e5e4d46c0a6691
    }

    // op_Addition(System.UInt128,System.UInt128).
    static function m_6dc9e5113016b92e(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        UInt128Of((UInt128IntegerOf(left) + UInt128IntegerOf(right)) % UInt128Limit)
    }

    // op_Subtraction(System.UInt128,System.UInt128).
    static function m_bb7be804dfff4eb7(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        UInt128Of((UInt128IntegerOf(left) - UInt128IntegerOf(right)) % UInt128Limit)
    }

    // op_Multiply(System.UInt128,System.UInt128).
    static function m_dfbcf6aa5392bd10(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        UInt128Of((UInt128IntegerOf(left) * UInt128IntegerOf(right)) % UInt128Limit)
    }

    // op_Division(System.UInt128,System.UInt128).
    static function m_c7be5050c610fe10(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
        requires UInt128IntegerOf(right) != 0
    {
        UInt128Of(UInt128IntegerOf(left) / UInt128IntegerOf(right))
    }

    // op_Modulus(System.UInt128,System.UInt128).
    static function m_b37b54adf7d23cfa(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
        requires UInt128IntegerOf(right) != 0
    {
        UInt128Of(UInt128IntegerOf(left) % UInt128IntegerOf(right))
    }

    // op_UnaryNegation(System.UInt128): the two's complement, as an unchecked operation.
    static function m_b02f4ea9ef6b9314(value: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        UInt128Of((-UInt128IntegerOf(value)) % UInt128Limit)
    }

    // op_Equality(System.UInt128,System.UInt128).
    static function m_2ccb89e31f066daa(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        left == right
    }

    // op_Inequality(System.UInt128,System.UInt128).
    static function m_e431822e54b03f92(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        left != right
    }

    // op_LessThan(System.UInt128,System.UInt128).
    static function m_7f08b6c38713af69(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        UInt128IntegerOf(left) < UInt128IntegerOf(right)
    }

    // op_LessThanOrEqual(System.UInt128,System.UInt128).
    static function m_10f707fb31cfb12d(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        UInt128IntegerOf(left) <= UInt128IntegerOf(right)
    }

    // op_GreaterThan(System.UInt128,System.UInt128).
    static function m_fbd0a41191455f0f(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        UInt128IntegerOf(left) > UInt128IntegerOf(right)
    }

    // op_GreaterThanOrEqual(System.UInt128,System.UInt128).
    static function m_a7c0014b79d1927c(left: x_d1e5e4d46c0a6691, right: x_d1e5e4d46c0a6691): bool
    {
        UInt128IntegerOf(left) >= UInt128IntegerOf(right)
    }

    // op_Implicit(System.UInt32)~System.UInt128.
    static function m_d78d6a6da528acdd(value: uint32): x_d1e5e4d46c0a6691
    {
        UInt128Of(value as int)
    }

    // op_Implicit(System.UInt64)~System.UInt128.
    static function m_12e480dcd877e5ed(value: uint64): x_d1e5e4d46c0a6691
    {
        UInt128Of(value as int)
    }

    // op_Explicit(System.UInt128)~System.Int32: the low-order bits, as an unchecked conversion.
    static function m_e5f06a6f6ae2ece6(value: x_d1e5e4d46c0a6691): int32
    {
        Wrap_int32(UInt128IntegerOf(value))
    }

    // op_Explicit(System.UInt128)~System.Int64.
    static function m_9d3f6afedaa29924(value: x_d1e5e4d46c0a6691): int64
    {
        Wrap_int64(UInt128IntegerOf(value))
    }

    // Max(System.UInt128,System.UInt128).
    static function m_6cbbc285f3f7c449(x: x_d1e5e4d46c0a6691, y: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        if UInt128IntegerOf(x) >= UInt128IntegerOf(y) then x else y
    }

    // Min(System.UInt128,System.UInt128).
    static function m_1348bf4b9a1c08a6(x: x_d1e5e4d46c0a6691, y: x_d1e5e4d46c0a6691): x_d1e5e4d46c0a6691
    {
        if UInt128IntegerOf(x) <= UInt128IntegerOf(y) then x else y
    }

    // CompareTo(System.UInt128).
    function m_c6f0a7fd7e2616d8(value: x_d1e5e4d46c0a6691): int32
    {
        CompareInts(UInt128IntegerOf(this), UInt128IntegerOf(value))
    }

    // Equals(System.UInt128).
    function m_66501bd41fb22ae1(other: x_d1e5e4d46c0a6691): bool
    {
        this == other
    }
}

function UInt128Of(x: int): x_d1e5e4d46c0a6691
    requires 0 <= x < UInt128Limit
{
    if x == 0 then y_d1e5e4d46c0a6691 else UInt128Value(x)
}

function UInt128IntegerOf(value: x_d1e5e4d46c0a6691): int
    ensures 0 <= UInt128IntegerOf(value) < UInt128Limit
{
    if value.UInt128Value? then value.UInt128Integer else 0
}
