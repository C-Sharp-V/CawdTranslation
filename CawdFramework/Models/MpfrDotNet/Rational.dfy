// MpirDotNet.mpq_t and MpirDotNet.mpz_t, the exact rational and integer types of the dlebansais.MpfrDotNet package, as the newtypes rational and integer,
// with fixed names, over real and int: their arithmetic is exact, and Dafny reasons on the values the code computes. An instance is a reference to a
// native value, but the supported members never modify an instance, so that it can be modeled by its value. An operand that can be null in C# has the
// type Nullable<rational> or Nullable<integer>: MpfrDotNet orders null before any value. The exceptions that MpfrDotNet throws for a division by zero, a
// value out of range, NaN or an infinity are preconditions.

// MpirDotNet.mpq_t: an exact rational number. Its members are framework functions that read no mutable state, since every supported member creates a
// new instance or reads a value (see the Exact Rationals section of the framework specification).
newtype rational = real
{
    // #ctor: zero.
    static function n_ffc246a22625ed10(): rational
    {
        0.0
    }

    // #ctor(MpirDotNet.mpq_t).
    static function n_4ae49eec2a1d6dea(other: rational): rational
    {
        other
    }

    // #ctor(MpirDotNet.mpz_t).
    static function n_9b90db0c031cf722(source: integer): rational
    {
        source as int as real as rational
    }

    // #ctor(System.Int64).
    static function n_5f5b37d5cf429fee(op: int64): rational
    {
        op as int as real as rational
    }

    // #ctor(System.UInt64).
    static function n_60ad6d294a6e27ad(op: uint64): rational
    {
        op as int as real as rational
    }

    // #ctor(System.Int64,System.UInt64): DivideByZeroException, for a zero denominator, is a precondition.
    static function n_86914f6bf18d80ea(numerator: int64, denominator: uint64): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(System.Int64,System.UInt64,System.Boolean): DivideByZeroException, for a zero denominator, is a precondition. The obsolete parameter is
    // ignored, since every value is canonical.
    static function n_c71c964fadd16f05(numerator: int64, denominator: uint64, canonicalize: bool): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(System.UInt64,System.UInt64): DivideByZeroException, for a zero denominator, is a precondition.
    static function n_c0b4e566d64dea53(numerator: uint64, denominator: uint64): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(System.UInt64,System.UInt64,System.Boolean): DivideByZeroException, for a zero denominator, is a precondition. The obsolete parameter is
    // ignored, since every value is canonical.
    static function n_65a21994b18a48ab(numerator: uint64, denominator: uint64, canonicalize: bool): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(MpirDotNet.mpz_t,MpirDotNet.mpz_t): DivideByZeroException, for a zero denominator, is a precondition.
    static function n_1a8db60c365774c0(numerator: integer, denominator: integer): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(MpirDotNet.mpz_t,MpirDotNet.mpz_t,System.Boolean): DivideByZeroException, for a zero denominator, is a precondition. The obsolete
    // parameter is ignored, since every value is canonical.
    static function n_c5273158050f95e3(numerator: integer, denominator: integer, canonicalize: bool): rational
        requires denominator != 0
    {
        ((numerator as int as real) / (denominator as int as real)) as rational
    }

    // #ctor(System.Double): the exact value. OverflowException, for NaN or an infinity, is a precondition.
    static function n_2e3019e525ace504(op: float64): rational
        requires op.Finite?
    {
        op.v as rational
    }

    // get_Sign: -1, 0 or 1.
    function m_799f86146638fd7a(): int32
    {
        SignOf(this as real) as int32
    }

    // Abs.
    function m_ef68818cc22e3cbb(): rational
    {
        if this < 0.0 then -this else this
    }

    // Inverse: DivideByZeroException, for zero, is a precondition.
    function m_bfe272f94fb0a6e5(): rational
        requires this != 0.0
    {
        1.0 / this
    }

    // Equals(MpirDotNet.mpq_t): false for null.
    predicate m_6b6670d5d7a46f53(other: Nullable<rational>)
    {
        other.HasValue? && other.Value == this
    }

    // IsEqualTo(MpirDotNet.mpq_t).
    predicate m_fd186a941781286e(other: rational)
    {
        other == this
    }

    // CompareTo(MpirDotNet.mpq_t): only the sign of the result is specified, positive for null.
    function {:axiom} m_6db6d64d74e5d226(other: Nullable<rational>): int32
        ensures other.NoValue? ==> m_6db6d64d74e5d226(other) > 0
        ensures other.HasValue? ==> HasSign(m_6db6d64d74e5d226(other), SignOf(this as real - (other.Value as real)))

    // CompareTo(MpirDotNet.mpz_t): only the sign of the result is specified, positive for null.
    function {:axiom} m_a5daa99089ae2ae7(other: Nullable<integer>): int32
        ensures other.NoValue? ==> m_a5daa99089ae2ae7(other) > 0
        ensures other.HasValue? ==> HasSign(m_a5daa99089ae2ae7(other), SignOf(this as real - (other.Value as int as real)))

    // CompareTo(System.Int64): only the sign of the result is specified.
    function {:axiom} m_051bf4aa867603b2(other: int64): int32
        ensures HasSign(m_051bf4aa867603b2(other), SignOf(this as real - (other as int as real)))

    // CompareTo(System.UInt64): only the sign of the result is specified.
    function {:axiom} m_ca13528c267957c0(other: uint64): int32
        ensures HasSign(m_ca13528c267957c0(other), SignOf(this as real - (other as int as real)))

    // CompareTo(System.Double): only the sign of the result is specified, positive for NaN, and an infinity is beyond any value.
    function {:axiom} m_c43c1dd54d49f91d(other: float64): int32
        ensures other.NaN? ==> m_c43c1dd54d49f91d(other) > 0
        ensures !other.NaN? ==> HasSign(m_c43c1dd54d49f91d(other), CompareWithFloat(this as real, other))

    // GetDenominator: a positive denominator, 1 for an integer value. Every value of MpfrDotNet is canonical, but only this consequence of the canonical
    // form is stated, which Dafny can use without nonlinear reasoning.
    function {:axiom} m_f5543ede36c49aee(): integer
        ensures m_f5543ede36c49aee() > 0
        ensures this as real == (this as real).Floor as real ==> m_f5543ede36c49aee() == 1

    // GetNumerator: the numerator of the fraction whose denominator is GetDenominator, the value itself for an integer value. Its floor division by the
    // denominator, which is positive, is the floor of the value, which Dafny cannot derive from the quotient of reals without nonlinear reasoning.
    function {:axiom} m_dca9832cd0b82578(): integer
        ensures (m_dca9832cd0b82578() as int as real) / (m_f5543ede36c49aee() as int as real) == this as real
        ensures this as real == (this as real).Floor as real ==> m_dca9832cd0b82578() as int == (this as real).Floor
        ensures (m_dca9832cd0b82578() as int) / (m_f5543ede36c49aee() as int) == (this as real).Floor

    // op_Addition(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static function m_391c6b86967b8c1f(x: rational, y: rational): rational
    {
        x + y
    }

    // op_Subtraction(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static function m_1fe4e8e470beba4f(x: rational, y: rational): rational
    {
        x - y
    }

    // op_Multiply(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static function m_2c2d97516e38a2e1(x: rational, y: rational): rational
    {
        x * y
    }

    // op_Division(MpirDotNet.mpq_t,MpirDotNet.mpq_t): DivideByZeroException, for a zero divisor, is a precondition.
    static function m_25ceb4d842fcf580(x: rational, y: rational): rational
        requires y != 0.0
    {
        x / y
    }

    // op_UnaryNegation(MpirDotNet.mpq_t).
    static function m_545fb322e381b51c(x: rational): rational
    {
        -x
    }

    // op_Implicit(System.Int32)~MpirDotNet.mpq_t: exact.
    static function m_ff7ef6923486254b(value: int32): rational
    {
        value as int as real as rational
    }

    // op_Implicit(System.UInt32)~MpirDotNet.mpq_t: exact.
    static function m_c10cc30407be098d(value: uint32): rational
    {
        value as int as real as rational
    }

    // op_Implicit(System.Int64)~MpirDotNet.mpq_t: exact.
    static function m_617868a958d421ea(value: int64): rational
    {
        value as int as real as rational
    }

    // op_Implicit(System.UInt64)~MpirDotNet.mpq_t: exact.
    static function m_4da903bb1f10e7a9(value: uint64): rational
    {
        value as int as real as rational
    }

    // op_Implicit(System.Single)~MpirDotNet.mpq_t: the exact value. OverflowException, for NaN or an infinity, is a precondition.
    static function m_f2aad4daa99e286b(value: float32): rational
        requires value.Finite?
    {
        value.v as rational
    }

    // op_Implicit(System.Double)~MpirDotNet.mpq_t: the exact value. OverflowException, for NaN or an infinity, is a precondition.
    static function m_6252f3a0443af6e4(value: float64): rational
        requires value.Finite?
    {
        value.v as rational
    }

    // op_Explicit(MpirDotNet.mpq_t)~System.Double: rounded to nearest.
    static function m_83c9d620462adfa9(value: rational): float64
    {
        Round64(value as real)
    }

    // op_Explicit(MpirDotNet.mpq_t)~System.Single: rounded once, to nearest.
    static function m_e5970f8fa3810a05(value: rational): float32
    {
        Round32(value as real)
    }

    // op_LessThan(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_568e844438515936(x: Nullable<rational>, y: Nullable<rational>)
    {
        NullFirstLess(RationalOrNull(x), RationalOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_5eb605fc9d0e27ca(x: Nullable<rational>, y: Nullable<integer>)
    {
        NullFirstLess(RationalOrNull(x), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpq_t,System.Int64).
    static predicate m_624806dc4fc11043(x: Nullable<rational>, y: int64)
    {
        NullFirstLess(RationalOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.Int64,MpirDotNet.mpq_t).
    static predicate m_b0c789f977357ba3(x: int64, y: Nullable<rational>)
    {
        NullFirstLess(HasValue(x as real), RationalOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_f15e3a1257cfe94b(x: Nullable<rational>, y: uint64)
    {
        NullFirstLess(RationalOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_300300475bdeaa95(x: uint64, y: Nullable<rational>)
    {
        NullFirstLess(HasValue(x as real), RationalOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpq_t,System.Double).
    static predicate m_43b93ee0625f0265(x: Nullable<rational>, y: float64)
    {
        NullFirstLessThanFloat(RationalOrNull(x), y)
    }

    // op_LessThan(System.Double,MpirDotNet.mpq_t).
    static predicate m_c23af71a028c1bec(x: float64, y: Nullable<rational>)
    {
        NullFirstGreaterThanFloat(RationalOrNull(y), x)
    }

    // op_LessThanOrEqual(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_dbd41176f2de32d7(x: Nullable<rational>, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(RationalOrNull(x), RationalOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_abf509e6bb065d8a(x: Nullable<rational>, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(RationalOrNull(x), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpq_t,System.Int64).
    static predicate m_da50473f45d94059(x: Nullable<rational>, y: int64)
    {
        NullFirstLessOrEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.Int64,MpirDotNet.mpq_t).
    static predicate m_f2bd9dbf5454ad83(x: int64, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_5186927001a6fee3(x: Nullable<rational>, y: uint64)
    {
        NullFirstLessOrEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_62f6cd3272fa274f(x: uint64, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpq_t,System.Double).
    static predicate m_b543b5550623ba98(x: Nullable<rational>, y: float64)
    {
        NullFirstLessOrEqualToFloat(RationalOrNull(x), y)
    }

    // op_LessThanOrEqual(System.Double,MpirDotNet.mpq_t).
    static predicate m_3aedebd31fb7471d(x: float64, y: Nullable<rational>)
    {
        NullFirstGreaterOrEqualToFloat(RationalOrNull(y), x)
    }

    // op_GreaterThan(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_cea6106ca052a692(x: Nullable<rational>, y: Nullable<rational>)
    {
        NullFirstLess(RationalOrNull(y), RationalOrNull(x))
    }

    // op_GreaterThan(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_80995b93ef84eaa5(x: Nullable<rational>, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), RationalOrNull(x))
    }

    // op_GreaterThan(MpirDotNet.mpq_t,System.Int64).
    static predicate m_472e8386d879dd09(x: Nullable<rational>, y: int64)
    {
        NullFirstLess(HasValue(y as real), RationalOrNull(x))
    }

    // op_GreaterThan(System.Int64,MpirDotNet.mpq_t).
    static predicate m_e09125a4e947cbce(x: int64, y: Nullable<rational>)
    {
        NullFirstLess(RationalOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_ca889295b3e55c6a(x: Nullable<rational>, y: uint64)
    {
        NullFirstLess(HasValue(y as real), RationalOrNull(x))
    }

    // op_GreaterThan(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_929623710e6ea392(x: uint64, y: Nullable<rational>)
    {
        NullFirstLess(RationalOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpq_t,System.Double).
    static predicate m_f1d7ed658c520895(x: Nullable<rational>, y: float64)
    {
        NullFirstGreaterThanFloat(RationalOrNull(x), y)
    }

    // op_GreaterThan(System.Double,MpirDotNet.mpq_t).
    static predicate m_d2d243625e619346(x: float64, y: Nullable<rational>)
    {
        NullFirstLessThanFloat(RationalOrNull(y), x)
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_607090e1bd69d409(x: Nullable<rational>, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(RationalOrNull(y), RationalOrNull(x))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_58326f49d0c812ce(x: Nullable<rational>, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), RationalOrNull(x))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpq_t,System.Int64).
    static predicate m_f89653a512d547a2(x: Nullable<rational>, y: int64)
    {
        NullFirstLessOrEqual(HasValue(y as real), RationalOrNull(x))
    }

    // op_GreaterThanOrEqual(System.Int64,MpirDotNet.mpq_t).
    static predicate m_cc019614417e921a(x: int64, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(RationalOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_b4dfb90ad1566dda(x: Nullable<rational>, y: uint64)
    {
        NullFirstLessOrEqual(HasValue(y as real), RationalOrNull(x))
    }

    // op_GreaterThanOrEqual(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_ec5b12386fb5f804(x: uint64, y: Nullable<rational>)
    {
        NullFirstLessOrEqual(RationalOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpq_t,System.Double).
    static predicate m_3810ce387e02154f(x: Nullable<rational>, y: float64)
    {
        NullFirstGreaterOrEqualToFloat(RationalOrNull(x), y)
    }

    // op_GreaterThanOrEqual(System.Double,MpirDotNet.mpq_t).
    static predicate m_5685a28e6040542d(x: float64, y: Nullable<rational>)
    {
        NullFirstLessOrEqualToFloat(RationalOrNull(y), x)
    }

    // op_Equality(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_fe189e7645f5b40f(x: Nullable<rational>, y: Nullable<rational>)
    {
        NullFirstEqual(RationalOrNull(x), RationalOrNull(y))
    }

    // op_Equality(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_15d4ece7d8c9ff0f(x: Nullable<rational>, y: Nullable<integer>)
    {
        NullFirstEqual(RationalOrNull(x), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpq_t,System.Int64).
    static predicate m_d29cf937ad993c39(x: Nullable<rational>, y: int64)
    {
        NullFirstEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.Int64,MpirDotNet.mpq_t).
    static predicate m_24787e918a26b264(x: int64, y: Nullable<rational>)
    {
        NullFirstEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_Equality(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_5ea2f51aeda7e0dc(x: Nullable<rational>, y: uint64)
    {
        NullFirstEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_cbe14b3876693f0b(x: uint64, y: Nullable<rational>)
    {
        NullFirstEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_Equality(MpirDotNet.mpq_t,System.Double).
    static predicate m_17e0442ce7d8ed50(x: Nullable<rational>, y: float64)
    {
        NullFirstEqualToFloat(RationalOrNull(x), y)
    }

    // op_Equality(System.Double,MpirDotNet.mpq_t).
    static predicate m_de56aeb700daee02(x: float64, y: Nullable<rational>)
    {
        NullFirstEqualToFloat(RationalOrNull(y), x)
    }

    // op_Inequality(MpirDotNet.mpq_t,MpirDotNet.mpq_t).
    static predicate m_53576fe793720a16(x: Nullable<rational>, y: Nullable<rational>)
    {
        !NullFirstEqual(RationalOrNull(x), RationalOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpq_t,MpirDotNet.mpz_t).
    static predicate m_b68eaa32ef079ef0(x: Nullable<rational>, y: Nullable<integer>)
    {
        !NullFirstEqual(RationalOrNull(x), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpq_t,System.Int64).
    static predicate m_f908376070ed885c(x: Nullable<rational>, y: int64)
    {
        !NullFirstEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.Int64,MpirDotNet.mpq_t).
    static predicate m_8ac6132b7fdf8ab2(x: int64, y: Nullable<rational>)
    {
        !NullFirstEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpq_t,System.UInt64).
    static predicate m_166333942c06cc6b(x: Nullable<rational>, y: uint64)
    {
        !NullFirstEqual(RationalOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.UInt64,MpirDotNet.mpq_t).
    static predicate m_6f4e0cc4cdfb7c35(x: uint64, y: Nullable<rational>)
    {
        !NullFirstEqual(HasValue(x as real), RationalOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpq_t,System.Double).
    static predicate m_185bc7aac344ec1d(x: Nullable<rational>, y: float64)
    {
        !NullFirstEqualToFloat(RationalOrNull(x), y)
    }

    // op_Inequality(System.Double,MpirDotNet.mpq_t).
    static predicate m_eaf4d5c390c398c4(x: float64, y: Nullable<rational>)
    {
        !NullFirstEqualToFloat(RationalOrNull(y), x)
    }
}

// MpirDotNet.mpz_t: an integer of unlimited size. Its members are framework functions that read no mutable state, as those of mpq_t.
newtype integer = int
{
    // #ctor: zero.
    static function n_a8ffec6e032c8e43(): integer
    {
        0
    }

    // #ctor(MpirDotNet.mpz_t).
    static function n_4679f9d9a2f2e3eb(other: integer): integer
    {
        other
    }

    // #ctor(System.Int32).
    static function n_a279b8f7e2ecd338(op: int32): integer
    {
        op as int as integer
    }

    // #ctor(System.UInt32).
    static function n_9ee1caf22c371b0e(op: uint32): integer
    {
        op as int as integer
    }

    // #ctor(System.Int64).
    static function n_c709e4a5af3ee9d5(op: int64): integer
    {
        op as int as integer
    }

    // #ctor(System.UInt64).
    static function n_f5c219bfc7ad8ba6(op: uint64): integer
    {
        op as int as integer
    }

    // #ctor(System.Double): truncated toward zero. OverflowException, for NaN or an infinity, is a precondition.
    static function n_4c0e85501be6c614(op: float64): integer
        requires op.Finite?
    {
        FloatTruncate(op) as integer
    }

    // #ctor(System.Numerics.BigInteger): exact.
    static function n_e473e36a76d760ea(op: x_1ef6946a4c7eaaaa): integer
    {
        BigIntegerIntegerOf(op) as integer
    }

    // get_Zero.
    static function m_60c3b239362f2fe6(): integer
    {
        0
    }

    // get_One.
    static function m_6dbf3ef54471130d(): integer
    {
        1
    }

    // get_Two.
    static function m_e97b46c454c7fef2(): integer
    {
        2
    }

    // get_Three.
    static function m_412f06dbacb1ef73(): integer
    {
        3
    }

    // get_Ten.
    static function m_d83bb412dfc83234(): integer
    {
        10
    }

    // get_NegativeOne.
    static function m_44731660302093ba(): integer
    {
        -1
    }

    // get_NegativeTwo.
    static function m_672fa188fe785b84(): integer
    {
        -2
    }

    // get_NegativeThree.
    static function m_66c01f1373bb92d4(): integer
    {
        -3
    }

    // get_NegativeTen.
    static function m_6e27046af9810bc1(): integer
    {
        -10
    }

    // get_Sign: -1, 0 or 1.
    function m_799f86146638fd7a(): int32
    {
        if this < 0 then -1 else if this > 0 then 1 else 0
    }

    // Abs.
    function m_ef68818cc22e3cbb(): integer
    {
        if this < 0 then -this else this
    }

    // Equals(MpirDotNet.mpz_t): false for null.
    predicate m_c0aa1378372c3ac6(other: Nullable<integer>)
    {
        other.HasValue? && other.Value == this
    }

    // CompareTo(MpirDotNet.mpz_t): only the sign of the result is specified, positive for null.
    function {:axiom} m_a5daa99089ae2ae7(other: Nullable<integer>): int32
        ensures other.NoValue? ==> m_a5daa99089ae2ae7(other) > 0
        ensures other.HasValue? ==> HasSign(m_a5daa99089ae2ae7(other), SignOf((this as int as real) - (other.Value as int as real)))

    // CompareTo(System.Int64): only the sign of the result is specified.
    function {:axiom} m_051bf4aa867603b2(other: int64): int32
        ensures HasSign(m_051bf4aa867603b2(other), SignOf((this as int as real) - (other as int as real)))

    // CompareTo(System.UInt64): only the sign of the result is specified.
    function {:axiom} m_ca13528c267957c0(other: uint64): int32
        ensures HasSign(m_ca13528c267957c0(other), SignOf((this as int as real) - (other as int as real)))

    // CompareTo(System.Single): only the sign of the result is specified, positive for NaN, and an infinity is beyond any value.
    function {:axiom} m_4268aaddcc633525(other: float32): int32
        ensures other.NaN? ==> m_4268aaddcc633525(other) > 0
        ensures !other.NaN? ==> HasSign(m_4268aaddcc633525(other), CompareWithFloat(this as int as real, other))

    // CompareTo(System.Double): only the sign of the result is specified, positive for NaN, and an infinity is beyond any value.
    function {:axiom} m_c43c1dd54d49f91d(other: float64): int32
        ensures other.NaN? ==> m_c43c1dd54d49f91d(other) > 0
        ensures !other.NaN? ==> HasSign(m_c43c1dd54d49f91d(other), CompareWithFloat(this as int as real, other))

    // Quotient(MpirDotNet.mpz_t,MpirDotNet.Rounding): supported only toward negative infinity (2), and for a positive divisor, for which the floor
    // division is the Euclidean division of Dafny.
    function m_041e8e760de9b5fb(y: integer, rounding: u_d206a0c5600b6867): integer
        requires rounding == 2 && y > 0
    {
        this / y
    }

    // Quotient(System.UInt64,MpirDotNet.Rounding): as with an mpz_t divisor.
    function m_52b9e702d3924e13(y: uint64, rounding: u_d206a0c5600b6867): integer
        requires rounding == 2 && y > 0
    {
        this / (y as int as integer)
    }

    // Remainder(MpirDotNet.mpz_t,MpirDotNet.Rounding): supported only toward negative infinity (2), and for a positive divisor, for which the floor
    // division is the Euclidean division of Dafny.
    function m_ab25e18d8ec7dfb2(y: integer, rounding: u_d206a0c5600b6867): integer
        requires rounding == 2 && y > 0
    {
        this % y
    }

    // Remainder(System.UInt64,MpirDotNet.Rounding): as with an mpz_t divisor.
    function m_2b213b0c9debc61d(y: uint64, rounding: u_d206a0c5600b6867): integer
        requires rounding == 2 && y > 0
    {
        this % (y as int as integer)
    }

    // op_Addition(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static function m_1bc56fad2d3e2e61(x: integer, y: integer): integer
    {
        x + y
    }

    // op_Addition(MpirDotNet.mpz_t,System.Int64).
    static function m_1c57d0df08a2e532(x: integer, y: int64): integer
    {
        x + (y as int as integer)
    }

    // op_Addition(System.Int64,MpirDotNet.mpz_t).
    static function m_de781a40a0746259(x: int64, y: integer): integer
    {
        (x as int as integer) + y
    }

    // op_Addition(MpirDotNet.mpz_t,System.UInt64).
    static function m_b64baa9eae36c29b(x: integer, y: uint64): integer
    {
        x + (y as int as integer)
    }

    // op_Addition(System.UInt64,MpirDotNet.mpz_t).
    static function m_5626d79cba3076e3(x: uint64, y: integer): integer
    {
        (x as int as integer) + y
    }

    // op_Subtraction(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static function m_cb3141598a5ebc4b(x: integer, y: integer): integer
    {
        x - y
    }

    // op_Subtraction(MpirDotNet.mpz_t,System.Int64).
    static function m_ef343b989eceec25(x: integer, y: int64): integer
    {
        x - (y as int as integer)
    }

    // op_Subtraction(System.Int64,MpirDotNet.mpz_t).
    static function m_3b58d6857673f785(x: int64, y: integer): integer
    {
        (x as int as integer) - y
    }

    // op_Subtraction(MpirDotNet.mpz_t,System.UInt64).
    static function m_94cc6713b913012b(x: integer, y: uint64): integer
    {
        x - (y as int as integer)
    }

    // op_Subtraction(System.UInt64,MpirDotNet.mpz_t).
    static function m_71d268679ca724ec(x: uint64, y: integer): integer
    {
        (x as int as integer) - y
    }

    // op_Multiply(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static function m_ee4e1fcb164e2c8a(x: integer, y: integer): integer
    {
        x * y
    }

    // op_Multiply(MpirDotNet.mpz_t,System.Int64).
    static function m_95bc7688b2c7e716(x: integer, y: int64): integer
    {
        x * (y as int as integer)
    }

    // op_Multiply(System.Int64,MpirDotNet.mpz_t).
    static function m_5b49fd04bf1c7069(x: int64, y: integer): integer
    {
        (x as int as integer) * y
    }

    // op_Multiply(MpirDotNet.mpz_t,System.UInt64).
    static function m_f8230d4c8f8f3d07(x: integer, y: uint64): integer
    {
        x * (y as int as integer)
    }

    // op_Multiply(System.UInt64,MpirDotNet.mpz_t).
    static function m_551b681a9da5fb7c(x: uint64, y: integer): integer
    {
        (x as int as integer) * y
    }

    // op_UnaryNegation(MpirDotNet.mpz_t).
    static function m_831f50fd483caca9(x: integer): integer
    {
        -x
    }

    // op_Increment(MpirDotNet.mpz_t).
    static function m_1fe0785857e01a0c(x: integer): integer
    {
        x + 1
    }

    // op_Decrement(MpirDotNet.mpz_t).
    static function m_b88b463a1f714a68(x: integer): integer
    {
        x - 1
    }

    // op_Implicit(System.Byte)~MpirDotNet.mpz_t.
    static function m_a5497b79e1a3453c(value: uint8): integer
    {
        value as int as integer
    }

    // op_Implicit(System.Int16)~MpirDotNet.mpz_t.
    static function m_39d87a84368ce5f8(value: int16): integer
    {
        value as int as integer
    }

    // op_Implicit(System.UInt16)~MpirDotNet.mpz_t.
    static function m_5adf8884e662f477(value: uint16): integer
    {
        value as int as integer
    }

    // op_Implicit(System.Int32)~MpirDotNet.mpz_t.
    static function m_23d73bf5dd9a1471(value: int32): integer
    {
        value as int as integer
    }

    // op_Implicit(System.UInt32)~MpirDotNet.mpz_t.
    static function m_e3b5d1186cd7d2ee(value: uint32): integer
    {
        value as int as integer
    }

    // op_Implicit(System.Int64)~MpirDotNet.mpz_t.
    static function m_32b0c1759b2ad483(value: int64): integer
    {
        value as int as integer
    }

    // op_Implicit(System.UInt64)~MpirDotNet.mpz_t.
    static function m_53df0f54351b6257(value: uint64): integer
    {
        value as int as integer
    }

    // op_Implicit(System.Single)~MpirDotNet.mpz_t: truncated toward zero. OverflowException, for NaN or an infinity, is a precondition.
    static function m_da6e3b2ecf6598a6(value: float32): integer
        requires value.Finite?
    {
        FloatTruncate(value) as integer
    }

    // op_Implicit(System.Double)~MpirDotNet.mpz_t: truncated toward zero. OverflowException, for NaN or an infinity, is a precondition.
    static function m_d87d0dfcfdde4067(value: float64): integer
        requires value.Finite?
    {
        FloatTruncate(value) as integer
    }

    // op_Implicit(System.Numerics.BigInteger)~MpirDotNet.mpz_t: exact.
    static function m_092b6c5b02c2ee91(value: x_1ef6946a4c7eaaaa): integer
    {
        BigIntegerIntegerOf(value) as integer
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Byte: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_b2ab9f13914a3dbf(value: integer): uint8
        requires 0 <= value as int < 0x100
    {
        value as int as uint8
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Int16: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_2f7f155a6217058b(value: integer): int16
        requires -0x8000 <= value as int < 0x8000
    {
        value as int as int16
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.UInt16: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_a583cde0f4a4824b(value: integer): uint16
        requires 0 <= value as int < 0x1_0000
    {
        value as int as uint16
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Int32: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_977dbeca504deab7(value: integer): int32
        requires -0x8000_0000 <= value as int < 0x8000_0000
    {
        value as int as int32
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.UInt32: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_1f88118b54b78a53(value: integer): uint32
        requires 0 <= value as int < 0x1_0000_0000
    {
        value as int as uint32
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Int64: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_38156418c0778e18(value: integer): int64
        requires -0x8000_0000_0000_0000 <= value as int < 0x8000_0000_0000_0000
    {
        value as int as int64
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.UInt64: OverflowException, for a value out of the range of the type, is a precondition.
    static function m_d42f8bb2d77d8b29(value: integer): uint64
        requires 0 <= value as int < 0x1_0000_0000_0000_0000
    {
        value as int as uint64
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Double: rounded to nearest, as the conversion of the integer types.
    static function m_e4fac416d91f0ea7(value: integer): float64
    {
        IntegerToFloat64(value as int)
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Single: rounded to nearest, as the conversion of the integer types.
    static function m_29a02ea71851aecc(value: integer): float32
    {
        IntegerToFloat32(value as int)
    }

    // op_Explicit(MpirDotNet.mpz_t)~System.Numerics.BigInteger: exact.
    static function m_3c8a882a33f9b1c4(value: integer): x_1ef6946a4c7eaaaa
    {
        BigIntegerOf(value as int)
    }

    // op_LessThan(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_84c84f0f107e01f3(x: Nullable<integer>, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(x), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpz_t,System.Int32).
    static predicate m_83c8f074ab24126e(x: Nullable<integer>, y: int32)
    {
        NullFirstLess(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.Int32,MpirDotNet.mpz_t).
    static predicate m_7138efc379cd8be5(x: int32, y: Nullable<integer>)
    {
        NullFirstLess(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_bb99e61462b901ad(x: Nullable<integer>, y: uint32)
    {
        NullFirstLess(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_0ff1e4c0604d4565(x: uint32, y: Nullable<integer>)
    {
        NullFirstLess(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpz_t,System.Int64).
    static predicate m_697a84c2a2efe1f5(x: Nullable<integer>, y: int64)
    {
        NullFirstLess(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.Int64,MpirDotNet.mpz_t).
    static predicate m_71f9519fc100b674(x: int64, y: Nullable<integer>)
    {
        NullFirstLess(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_74c01e99db2d8c3c(x: Nullable<integer>, y: uint64)
    {
        NullFirstLess(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThan(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_cc20df7e278ce015(x: uint64, y: Nullable<integer>)
    {
        NullFirstLess(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThan(MpirDotNet.mpz_t,System.Single).
    static predicate m_06bfac1ba581cc1f(x: Nullable<integer>, y: float32)
    {
        NullFirstLessThanFloat(IntegerOrNull(x), y)
    }

    // op_LessThan(System.Single,MpirDotNet.mpz_t).
    static predicate m_60e97622945097ff(x: float32, y: Nullable<integer>)
    {
        NullFirstGreaterThanFloat(IntegerOrNull(y), x)
    }

    // op_LessThan(MpirDotNet.mpz_t,System.Double).
    static predicate m_5604e513933936a0(x: Nullable<integer>, y: float64)
    {
        NullFirstLessThanFloat(IntegerOrNull(x), y)
    }

    // op_LessThan(System.Double,MpirDotNet.mpz_t).
    static predicate m_900d0df41a0cb7c5(x: float64, y: Nullable<integer>)
    {
        NullFirstGreaterThanFloat(IntegerOrNull(y), x)
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_24cf29dc98adaa7a(x: Nullable<integer>, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(x), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.Int32).
    static predicate m_de10962b1c9a498c(x: Nullable<integer>, y: int32)
    {
        NullFirstLessOrEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.Int32,MpirDotNet.mpz_t).
    static predicate m_25d704322484ba0a(x: int32, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_7c3e87d969583253(x: Nullable<integer>, y: uint32)
    {
        NullFirstLessOrEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_828160c5ba20adea(x: uint32, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.Int64).
    static predicate m_e1a87eed8d127e34(x: Nullable<integer>, y: int64)
    {
        NullFirstLessOrEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.Int64,MpirDotNet.mpz_t).
    static predicate m_be75e480220350ae(x: int64, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_80e1fd77444509a6(x: Nullable<integer>, y: uint64)
    {
        NullFirstLessOrEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_LessThanOrEqual(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_eebff574d3ad6bb8(x: uint64, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.Single).
    static predicate m_549d737c275cbe87(x: Nullable<integer>, y: float32)
    {
        NullFirstLessOrEqualToFloat(IntegerOrNull(x), y)
    }

    // op_LessThanOrEqual(System.Single,MpirDotNet.mpz_t).
    static predicate m_1ac0c3f16eca6531(x: float32, y: Nullable<integer>)
    {
        NullFirstGreaterOrEqualToFloat(IntegerOrNull(y), x)
    }

    // op_LessThanOrEqual(MpirDotNet.mpz_t,System.Double).
    static predicate m_fc9a8624900e0a83(x: Nullable<integer>, y: float64)
    {
        NullFirstLessOrEqualToFloat(IntegerOrNull(x), y)
    }

    // op_LessThanOrEqual(System.Double,MpirDotNet.mpz_t).
    static predicate m_e6bb2d4fd9d6bd3a(x: float64, y: Nullable<integer>)
    {
        NullFirstGreaterOrEqualToFloat(IntegerOrNull(y), x)
    }

    // op_GreaterThan(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_98d4f553fcfb1748(x: Nullable<integer>, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), IntegerOrNull(x))
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.Int32).
    static predicate m_25ab4166a4d9531f(x: Nullable<integer>, y: int32)
    {
        NullFirstLess(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThan(System.Int32,MpirDotNet.mpz_t).
    static predicate m_d1935a46d47336c5(x: int32, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_3071f6c16416f26f(x: Nullable<integer>, y: uint32)
    {
        NullFirstLess(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThan(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_8eeb1d25e8226db4(x: uint32, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.Int64).
    static predicate m_dbc503db99436228(x: Nullable<integer>, y: int64)
    {
        NullFirstLess(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThan(System.Int64,MpirDotNet.mpz_t).
    static predicate m_aaf26cfdf8f48238(x: int64, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_36b6718618d583a5(x: Nullable<integer>, y: uint64)
    {
        NullFirstLess(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThan(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_f85989fed57d92b2(x: uint64, y: Nullable<integer>)
    {
        NullFirstLess(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.Single).
    static predicate m_d37cf1d1c50fc549(x: Nullable<integer>, y: float32)
    {
        NullFirstGreaterThanFloat(IntegerOrNull(x), y)
    }

    // op_GreaterThan(System.Single,MpirDotNet.mpz_t).
    static predicate m_568e98f379c8640e(x: float32, y: Nullable<integer>)
    {
        NullFirstLessThanFloat(IntegerOrNull(y), x)
    }

    // op_GreaterThan(MpirDotNet.mpz_t,System.Double).
    static predicate m_f3e9d4be55ed17a8(x: Nullable<integer>, y: float64)
    {
        NullFirstGreaterThanFloat(IntegerOrNull(x), y)
    }

    // op_GreaterThan(System.Double,MpirDotNet.mpz_t).
    static predicate m_8d5422dc26dab119(x: float64, y: Nullable<integer>)
    {
        NullFirstLessThanFloat(IntegerOrNull(y), x)
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_615adc66af68fa3f(x: Nullable<integer>, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), IntegerOrNull(x))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.Int32).
    static predicate m_c7cd788d7ee2869d(x: Nullable<integer>, y: int32)
    {
        NullFirstLessOrEqual(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThanOrEqual(System.Int32,MpirDotNet.mpz_t).
    static predicate m_b787ac495432f19d(x: int32, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_bebd45ab5b8db8f9(x: Nullable<integer>, y: uint32)
    {
        NullFirstLessOrEqual(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThanOrEqual(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_519f5bc461f3ae1b(x: uint32, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.Int64).
    static predicate m_cc8541d1bbf79f94(x: Nullable<integer>, y: int64)
    {
        NullFirstLessOrEqual(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThanOrEqual(System.Int64,MpirDotNet.mpz_t).
    static predicate m_3305eb1c63e63a05(x: int64, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_ab745189fe8aaeec(x: Nullable<integer>, y: uint64)
    {
        NullFirstLessOrEqual(HasValue(y as real), IntegerOrNull(x))
    }

    // op_GreaterThanOrEqual(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_0663a9afde6dab06(x: uint64, y: Nullable<integer>)
    {
        NullFirstLessOrEqual(IntegerOrNull(y), HasValue(x as real))
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.Single).
    static predicate m_d7233e67a648f1cc(x: Nullable<integer>, y: float32)
    {
        NullFirstGreaterOrEqualToFloat(IntegerOrNull(x), y)
    }

    // op_GreaterThanOrEqual(System.Single,MpirDotNet.mpz_t).
    static predicate m_768e383d306956dc(x: float32, y: Nullable<integer>)
    {
        NullFirstLessOrEqualToFloat(IntegerOrNull(y), x)
    }

    // op_GreaterThanOrEqual(MpirDotNet.mpz_t,System.Double).
    static predicate m_c9b32403649db0b9(x: Nullable<integer>, y: float64)
    {
        NullFirstGreaterOrEqualToFloat(IntegerOrNull(x), y)
    }

    // op_GreaterThanOrEqual(System.Double,MpirDotNet.mpz_t).
    static predicate m_b19870e928ad08b7(x: float64, y: Nullable<integer>)
    {
        NullFirstLessOrEqualToFloat(IntegerOrNull(y), x)
    }

    // op_Equality(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_f4227dd5927c82a1(x: Nullable<integer>, y: Nullable<integer>)
    {
        NullFirstEqual(IntegerOrNull(x), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpz_t,System.Int32).
    static predicate m_138b6d35666dff99(x: Nullable<integer>, y: int32)
    {
        NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.Int32,MpirDotNet.mpz_t).
    static predicate m_6e462a39069beedc(x: int32, y: Nullable<integer>)
    {
        NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_5c2c42ab53fa88f8(x: Nullable<integer>, y: uint32)
    {
        NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_92ae2e2f9c9f1f11(x: uint32, y: Nullable<integer>)
    {
        NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpz_t,System.Int64).
    static predicate m_437476259cec5a41(x: Nullable<integer>, y: int64)
    {
        NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.Int64,MpirDotNet.mpz_t).
    static predicate m_5586d3fa482667a3(x: int64, y: Nullable<integer>)
    {
        NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_b808c592f420f7ea(x: Nullable<integer>, y: uint64)
    {
        NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Equality(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_cc299a70d177e8eb(x: uint64, y: Nullable<integer>)
    {
        NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Equality(MpirDotNet.mpz_t,System.Single).
    static predicate m_7952a8cb6aba26d4(x: Nullable<integer>, y: float32)
    {
        NullFirstEqualToFloat(IntegerOrNull(x), y)
    }

    // op_Equality(System.Single,MpirDotNet.mpz_t).
    static predicate m_18539062f1b5b4ba(x: float32, y: Nullable<integer>)
    {
        NullFirstEqualToFloat(IntegerOrNull(y), x)
    }

    // op_Equality(MpirDotNet.mpz_t,System.Double).
    static predicate m_dbec7746d6f904de(x: Nullable<integer>, y: float64)
    {
        NullFirstEqualToFloat(IntegerOrNull(x), y)
    }

    // op_Equality(System.Double,MpirDotNet.mpz_t).
    static predicate m_937115730a5af580(x: float64, y: Nullable<integer>)
    {
        NullFirstEqualToFloat(IntegerOrNull(y), x)
    }

    // op_Inequality(MpirDotNet.mpz_t,MpirDotNet.mpz_t).
    static predicate m_675f8358f254b18f(x: Nullable<integer>, y: Nullable<integer>)
    {
        !NullFirstEqual(IntegerOrNull(x), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpz_t,System.Int32).
    static predicate m_5745ee7d7b189e3e(x: Nullable<integer>, y: int32)
    {
        !NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.Int32,MpirDotNet.mpz_t).
    static predicate m_3df575ad4b29aba2(x: int32, y: Nullable<integer>)
    {
        !NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpz_t,System.UInt32).
    static predicate m_6f4b92703dbefaea(x: Nullable<integer>, y: uint32)
    {
        !NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.UInt32,MpirDotNet.mpz_t).
    static predicate m_b5d7d4056c6f8812(x: uint32, y: Nullable<integer>)
    {
        !NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpz_t,System.Int64).
    static predicate m_f253376720e6485f(x: Nullable<integer>, y: int64)
    {
        !NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.Int64,MpirDotNet.mpz_t).
    static predicate m_e6bc10c5eb510919(x: int64, y: Nullable<integer>)
    {
        !NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpz_t,System.UInt64).
    static predicate m_ee1f7f02835ceac0(x: Nullable<integer>, y: uint64)
    {
        !NullFirstEqual(IntegerOrNull(x), HasValue(y as real))
    }

    // op_Inequality(System.UInt64,MpirDotNet.mpz_t).
    static predicate m_60da6ee7aba78d10(x: uint64, y: Nullable<integer>)
    {
        !NullFirstEqual(HasValue(x as real), IntegerOrNull(y))
    }

    // op_Inequality(MpirDotNet.mpz_t,System.Single).
    static predicate m_eb505a4d518f9882(x: Nullable<integer>, y: float32)
    {
        !NullFirstEqualToFloat(IntegerOrNull(x), y)
    }

    // op_Inequality(System.Single,MpirDotNet.mpz_t).
    static predicate m_cc1870f3f543975c(x: float32, y: Nullable<integer>)
    {
        !NullFirstEqualToFloat(IntegerOrNull(y), x)
    }

    // op_Inequality(MpirDotNet.mpz_t,System.Double).
    static predicate m_1af8b8e25a473b26(x: Nullable<integer>, y: float64)
    {
        !NullFirstEqualToFloat(IntegerOrNull(x), y)
    }

    // op_Inequality(System.Double,MpirDotNet.mpz_t).
    static predicate m_fe6e956cd7220d36(x: float64, y: Nullable<integer>)
    {
        !NullFirstEqualToFloat(IntegerOrNull(y), x)
    }
}

// MpirDotNet.Rounding, an enum: TowardZero (0), TowardPositiveInfinity (1) and TowardNegativeInfinity (2) (see the Enums section of the translation
// library specification).
newtype u_d206a0c5600b6867 = int32

// The value of an operand that can be null, as a real.
function RationalOrNull(x: Nullable<rational>): Nullable<real>
{
    if x.HasValue? then HasValue(x.Value as real) else NoValue
}

function IntegerOrNull(x: Nullable<integer>): Nullable<real>
{
    if x.HasValue? then HasValue(x.Value as int as real) else NoValue
}

// The order of MpfrDotNet, in which null is before any value, and equal to itself.
predicate NullFirstLess(x: Nullable<real>, y: Nullable<real>)
{
    y.HasValue? && (x.NoValue? || x.Value < y.Value)
}

predicate NullFirstLessOrEqual(x: Nullable<real>, y: Nullable<real>)
{
    x.NoValue? || (y.HasValue? && x.Value <= y.Value)
}

predicate NullFirstEqual(x: Nullable<real>, y: Nullable<real>)
{
    if x.NoValue? then y.NoValue? else y.HasValue? && x.Value == y.Value
}

// The sign of x - d for a double or a float d that is not NaN, compared with its exact value: an infinity is beyond any value.
function CompareWithFloat(x: real, d: FloatValue): int
    requires !d.NaN?
{
    match d
    case PosInf => -1
    case NegInf => 1
    case Finite(v) => SignOf(x - v)
}

// The comparisons of a value that can be null with a double or a float: null is before any double, including NaN, and a comparison of a value with NaN
// is false, except !=.
predicate NullFirstLessThanFloat(x: Nullable<real>, d: FloatValue)
{
    x.NoValue? || (!d.NaN? && CompareWithFloat(x.Value, d) < 0)
}

predicate NullFirstLessOrEqualToFloat(x: Nullable<real>, d: FloatValue)
{
    x.NoValue? || (!d.NaN? && CompareWithFloat(x.Value, d) <= 0)
}

predicate NullFirstGreaterThanFloat(x: Nullable<real>, d: FloatValue)
{
    x.HasValue? && !d.NaN? && CompareWithFloat(x.Value, d) > 0
}

predicate NullFirstGreaterOrEqualToFloat(x: Nullable<real>, d: FloatValue)
{
    x.HasValue? && !d.NaN? && CompareWithFloat(x.Value, d) >= 0
}

predicate NullFirstEqualToFloat(x: Nullable<real>, d: FloatValue)
{
    x.HasValue? && !d.NaN? && CompareWithFloat(x.Value, d) == 0
}

// -1, 0 or 1, according to the sign of x.
function SignOf(x: real): int
{
    if x < 0.0 then -1 else if x > 0.0 then 1 else 0
}

// Whether a result of CompareTo has the sign s: MPIR and GMP don't guarantee that it is -1, 0 or 1.
predicate HasSign(result: int32, s: int)
{
    (s < 0 ==> result < 0) && (s == 0 ==> result == 0) && (s > 0 ==> result > 0)
}
