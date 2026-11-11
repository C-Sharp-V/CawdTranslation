// System.Numerics.BigInteger: a datatype whose y_ constructor without fields is the default value, zero, and whose other constructor holds an integer
// that is not zero, so that each value has one representation (see TimeTypes.dfy). Its arithmetic is exact. DivideByZeroException, thrown by a division,
// and OverflowException, thrown by a conversion to a smaller type, are preconditions.

type NonZeroInt = x: int | x != 0 witness 1

datatype x_1ef6946a4c7eaaaa = y_1ef6946a4c7eaaaa | BigIntegerValue(BigIntegerInteger: NonZeroInt)
{
    // #ctor(System.Int32).
    static method n_193340aedba7019c(value: int32) returns (result: x_1ef6946a4c7eaaaa)
        ensures result == BigIntegerOf(value as int)
    {
        result := BigIntegerOf(value as int);
    }

    // #ctor(System.Int64).
    static method n_a8e03f2631db515c(value: int64) returns (result: x_1ef6946a4c7eaaaa)
        ensures result == BigIntegerOf(value as int)
    {
        result := BigIntegerOf(value as int);
    }

    // get_Zero.
    static function m_60c3b239362f2fe6(): x_1ef6946a4c7eaaaa
    {
        y_1ef6946a4c7eaaaa
    }

    // get_One.
    static function m_6dbf3ef54471130d(): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(1)
    }

    // get_MinusOne.
    static function m_62749b98f2d18930(): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(-1)
    }

    // get_IsZero.
    function m_ea10a3ecff16f073(): bool
    {
        this.y_1ef6946a4c7eaaaa?
    }

    // get_IsOne.
    function m_dc925aa83219fd42(): bool
    {
        BigIntegerIntegerOf(this) == 1
    }

    // get_IsEven.
    function m_c1dea88898463b6f(): bool
    {
        BigIntegerIntegerOf(this) % 2 == 0
    }

    // get_Sign.
    function m_799f86146638fd7a(): int32
    {
        CompareInts(BigIntegerIntegerOf(this), 0)
    }

    // op_Addition(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_0bf5435f5d07d88e(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(BigIntegerIntegerOf(left) + BigIntegerIntegerOf(right))
    }

    // op_Subtraction(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_a47b756c6a22bbb0(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(BigIntegerIntegerOf(left) - BigIntegerIntegerOf(right))
    }

    // op_Multiply(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_80dd55bd95f99309(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(BigIntegerIntegerOf(left) * BigIntegerIntegerOf(right))
    }

    // op_Division(System.Numerics.BigInteger,System.Numerics.BigInteger): truncated toward zero, as in C#.
    static function m_120e0586c7517a13(dividend: x_1ef6946a4c7eaaaa, divisor: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
        requires BigIntegerIntegerOf(divisor) != 0
    {
        BigIntegerOf(CsDiv(BigIntegerIntegerOf(dividend), BigIntegerIntegerOf(divisor)))
    }

    // op_Modulus(System.Numerics.BigInteger,System.Numerics.BigInteger): with the sign of the dividend, as in C#.
    static function m_5c724324a5eab4eb(dividend: x_1ef6946a4c7eaaaa, divisor: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
        requires BigIntegerIntegerOf(divisor) != 0
    {
        BigIntegerOf(CsMod(BigIntegerIntegerOf(dividend), BigIntegerIntegerOf(divisor)))
    }

    // op_UnaryNegation(System.Numerics.BigInteger).
    static function m_a5ffa7e3c649aad1(value: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(-BigIntegerIntegerOf(value))
    }

    // op_Equality(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_debe2be926e21310(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        left == right
    }

    // op_Inequality(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_5b35cb04fc238780(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        left != right
    }

    // op_LessThan(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_381fb209d6ca284e(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        BigIntegerIntegerOf(left) < BigIntegerIntegerOf(right)
    }

    // op_LessThanOrEqual(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_5cb8cbd9dfb7a63a(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        BigIntegerIntegerOf(left) <= BigIntegerIntegerOf(right)
    }

    // op_GreaterThan(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_54072b7bf9e9a100(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        BigIntegerIntegerOf(left) > BigIntegerIntegerOf(right)
    }

    // op_GreaterThanOrEqual(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_c76375ac0a44cdc0(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): bool
    {
        BigIntegerIntegerOf(left) >= BigIntegerIntegerOf(right)
    }

    // op_Implicit(System.Int32)~System.Numerics.BigInteger.
    static function m_45e0b46f1b9209f3(value: int32): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(value as int)
    }

    // op_Implicit(System.Int64)~System.Numerics.BigInteger.
    static function m_c5612fbcde02bbe2(value: int64): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(value as int)
    }

    // op_Explicit(System.Numerics.BigInteger)~System.Int32.
    static function m_807a2009c457b75e(value: x_1ef6946a4c7eaaaa): int32
        requires -0x8000_0000 <= BigIntegerIntegerOf(value) < 0x8000_0000
    {
        BigIntegerIntegerOf(value) as int32
    }

    // op_Explicit(System.Numerics.BigInteger)~System.Int64.
    static function m_ad86c342ef2b5c02(value: x_1ef6946a4c7eaaaa): int64
        requires InInt64Range(BigIntegerIntegerOf(value))
    {
        BigIntegerIntegerOf(value) as int64
    }

    // Abs(System.Numerics.BigInteger).
    static function m_ddd2cd892b1ce9f6(value: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(CsAbs(BigIntegerIntegerOf(value)))
    }

    // Pow(System.Numerics.BigInteger,System.Int32): ArgumentOutOfRangeException, thrown for a negative exponent, is a precondition.
    static function m_e093cba629d95850(value: x_1ef6946a4c7eaaaa, exponent: int32): x_1ef6946a4c7eaaaa
        requires exponent >= 0
    {
        BigIntegerOf(IntegerPower(BigIntegerIntegerOf(value), exponent as int))
    }

    // Max(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_900dc726b4ee3702(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        if BigIntegerIntegerOf(left) >= BigIntegerIntegerOf(right) then left else right
    }

    // Min(System.Numerics.BigInteger,System.Numerics.BigInteger).
    static function m_bbd991f78ca3200d(left: x_1ef6946a4c7eaaaa, right: x_1ef6946a4c7eaaaa): x_1ef6946a4c7eaaaa
    {
        if BigIntegerIntegerOf(left) <= BigIntegerIntegerOf(right) then left else right
    }

    // CompareTo(System.Numerics.BigInteger).
    function m_55d1be2d860466be(other: x_1ef6946a4c7eaaaa): int32
    {
        CompareInts(BigIntegerIntegerOf(this), BigIntegerIntegerOf(other))
    }

    // Equals(System.Numerics.BigInteger).
    function m_6c8cd29998ab3e82(other: x_1ef6946a4c7eaaaa): bool
    {
        this == other
    }
}

function BigIntegerOf(x: int): x_1ef6946a4c7eaaaa
{
    if x == 0 then y_1ef6946a4c7eaaaa else BigIntegerValue(x)
}

function BigIntegerIntegerOf(value: x_1ef6946a4c7eaaaa): int
{
    if value.BigIntegerValue? then value.BigIntegerInteger else 0
}

function IntegerPower(x: int, n: nat): int
{
    if n == 0 then 1 else x * IntegerPower(x, n - 1)
}
