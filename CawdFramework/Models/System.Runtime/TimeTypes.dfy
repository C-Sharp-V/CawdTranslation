// The time structures of System.Runtime: TimeSpan, DateTime, DateOnly and TimeOnly. Each is a datatype whose y_ constructor without fields is the
// default value, the zero of its number of ticks or days, and whose other constructor holds a value that is not zero. The models only build a value with
// the helpers below, so that each value has one representation, and the equality of Dafny is that of .NET. The getters, the comparisons and the
// arithmetic are framework functions that read no mutable state. An exception of .NET for a result out of range is a precondition.

const TicksPerMillisecond: int := 10_000
const TicksPerSecond: int := 10_000_000
const TicksPerMinute: int := 600_000_000
const TicksPerHour: int := 36_000_000_000
const TicksPerDay: int := 864_000_000_000

// The ticks of DateTime.MaxValue, the last tick of 9999-12-31, and the day number of DateOnly.MaxValue.
const MaxDateTimeTicks: int := 3_155_378_975_999_999_999
const MaxDayNumber: int := 3_652_058

type NonZeroInt64 = x: int64 | x != 0 witness 1
type DateTimeTicks = x: int64 | 0 < x as int <= MaxDateTimeTicks witness 1
type TimeOnlyTicks = x: int64 | 0 < x as int < TicksPerDay witness 1
type DayNumber = x: int32 | 0 < x as int <= MaxDayNumber witness 1

// System.TimeSpan: a number of ticks of 100 nanoseconds, which can be negative.
datatype x_50b9baa0e255aed1 = y_50b9baa0e255aed1 | TimeSpanValue(TimeSpanTicks: NonZeroInt64)
{
    // #ctor(System.Int64).
    static method n_c2d5b0670bb4f2cc(ticks: int64) returns (result: x_50b9baa0e255aed1)
        ensures result == TimeSpanOf(ticks as int)
    {
        result := TimeSpanOf(ticks as int);
    }

    // #ctor(System.Int32,System.Int32,System.Int32): ArgumentOutOfRangeException, thrown for a duration out of range, is a precondition.
    static method n_c82c6199d72fbc51(hours: int32, minutes: int32, seconds: int32) returns (result: x_50b9baa0e255aed1)
        requires InInt64Range((hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond)
        ensures result == TimeSpanOf((hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond)
    {
        result := TimeSpanOf((hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond);
    }

    // #ctor(System.Int32,System.Int32,System.Int32,System.Int32).
    static method n_1ceabb91b33ae4bf(days: int32, hours: int32, minutes: int32, seconds: int32) returns (result: x_50b9baa0e255aed1)
        requires InInt64Range((days as int * 86400 + hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond)
        ensures result == TimeSpanOf((days as int * 86400 + hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond)
    {
        result := TimeSpanOf((days as int * 86400 + hours as int * 3600 + minutes as int * 60 + seconds as int) * TicksPerSecond);
    }

    // FromTicks(System.Int64).
    static function m_40547bd41d78e20f(value: int64): x_50b9baa0e255aed1
    {
        TimeSpanOf(value as int)
    }

    // FromDays(System.Int32).
    static function m_8050f4216e76ce70(days: int32): x_50b9baa0e255aed1
        requires InInt64Range(days as int * TicksPerDay)
    {
        TimeSpanOf(days as int * TicksPerDay)
    }

    // FromHours(System.Int32).
    static function m_e064eaae3dffbfd6(hours: int32): x_50b9baa0e255aed1
        requires InInt64Range(hours as int * TicksPerHour)
    {
        TimeSpanOf(hours as int * TicksPerHour)
    }

    // FromMinutes(System.Int64).
    static function m_6cd60f19a54db395(minutes: int64): x_50b9baa0e255aed1
        requires InInt64Range(minutes as int * TicksPerMinute)
    {
        TimeSpanOf(minutes as int * TicksPerMinute)
    }

    // FromSeconds(System.Int64).
    static function m_41f2eaf67849687b(seconds: int64): x_50b9baa0e255aed1
        requires InInt64Range(seconds as int * TicksPerSecond)
    {
        TimeSpanOf(seconds as int * TicksPerSecond)
    }

    // FromMilliseconds(System.Int64).
    static function m_7c0f2b04a26f47ac(milliseconds: int64): x_50b9baa0e255aed1
        requires InInt64Range(milliseconds as int * TicksPerMillisecond)
    {
        TimeSpanOf(milliseconds as int * TicksPerMillisecond)
    }

    // get_Ticks.
    function m_1ecbaa87f69d4792(): int64
    {
        TimeSpanTicksOf(this)
    }

    // get_Days.
    function m_319011689f17fa01(): int32
    {
        CsDiv(TimeSpanTicksOf(this) as int, TicksPerDay) as int32
    }

    // get_Hours.
    function m_a546b6f100e08d0d(): int32
    {
        CsMod(CsDiv(TimeSpanTicksOf(this) as int, TicksPerHour), 24) as int32
    }

    // get_Minutes.
    function m_0b7ba68cb6bfffe7(): int32
    {
        CsMod(CsDiv(TimeSpanTicksOf(this) as int, TicksPerMinute), 60) as int32
    }

    // get_Seconds.
    function m_00c195d741ea8b8c(): int32
    {
        CsMod(CsDiv(TimeSpanTicksOf(this) as int, TicksPerSecond), 60) as int32
    }

    // get_Milliseconds.
    function m_7b987e8cfd5da0cf(): int32
    {
        CsMod(CsDiv(TimeSpanTicksOf(this) as int, TicksPerMillisecond), 1000) as int32
    }

    // get_TotalMilliseconds: the ticks converted to double, divided by the ticks of a millisecond, and limited to the range of the durations as .NET does.
    function m_4dea3c39bb23626b(): float64
    {
        var quotient := Divide64(IntegerToFloat64(TimeSpanTicksOf(this) as int), Literal64(10000.0, 10000, 0));

        if FloatGreater(quotient, MaxTotalMilliseconds()) then MaxTotalMilliseconds()
        else if FloatLess(quotient, MinTotalMilliseconds()) then MinTotalMilliseconds()
        else quotient
    }

    // Zero, a static readonly field.
    static function f_be8f1fb3e1e38cc4(): x_50b9baa0e255aed1
    {
        y_50b9baa0e255aed1
    }

    // MaxValue, a static readonly field.
    static function f_84932114e77466ff(): x_50b9baa0e255aed1
    {
        TimeSpanOf(0x7FFF_FFFF_FFFF_FFFF)
    }

    // Add(System.TimeSpan): OverflowException, thrown for a result out of range, is a precondition.
    function m_c03fcc4f29eb7b73(ts: x_50b9baa0e255aed1): x_50b9baa0e255aed1
        requires InInt64Range(TimeSpanTicksOf(this) as int + TimeSpanTicksOf(ts) as int)
    {
        TimeSpanOf(TimeSpanTicksOf(this) as int + TimeSpanTicksOf(ts) as int)
    }

    // Subtract(System.TimeSpan).
    function m_8c10c927e31df46b(ts: x_50b9baa0e255aed1): x_50b9baa0e255aed1
        requires InInt64Range(TimeSpanTicksOf(this) as int - TimeSpanTicksOf(ts) as int)
    {
        TimeSpanOf(TimeSpanTicksOf(this) as int - TimeSpanTicksOf(ts) as int)
    }

    // Duration: OverflowException, thrown for TimeSpan.MinValue, is a precondition.
    function m_4fc52a3c4c558b51(): x_50b9baa0e255aed1
        requires InInt64Range(CsAbs(TimeSpanTicksOf(this) as int))
    {
        TimeSpanOf(CsAbs(TimeSpanTicksOf(this) as int))
    }

    // Negate.
    function m_70f9aeef9aaa5b0e(): x_50b9baa0e255aed1
        requires InInt64Range(-(TimeSpanTicksOf(this) as int))
    {
        TimeSpanOf(-(TimeSpanTicksOf(this) as int))
    }

    // Compare(System.TimeSpan,System.TimeSpan).
    static function m_dc182f8647612d5e(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): int32
    {
        CompareInts(TimeSpanTicksOf(t1) as int, TimeSpanTicksOf(t2) as int)
    }

    // CompareTo(System.TimeSpan).
    function m_cb5c84325612f473(value: x_50b9baa0e255aed1): int32
    {
        CompareInts(TimeSpanTicksOf(this) as int, TimeSpanTicksOf(value) as int)
    }

    // Equals(System.TimeSpan).
    function m_702a7daec70170fe(obj: x_50b9baa0e255aed1): bool
    {
        this == obj
    }

    // Equals(System.TimeSpan,System.TimeSpan).
    static function m_818e5cf4f33e3a03(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        t1 == t2
    }

    // op_Addition(System.TimeSpan,System.TimeSpan).
    static function m_f4dcb07a6bb422a9(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): x_50b9baa0e255aed1
        requires InInt64Range(TimeSpanTicksOf(t1) as int + TimeSpanTicksOf(t2) as int)
    {
        TimeSpanOf(TimeSpanTicksOf(t1) as int + TimeSpanTicksOf(t2) as int)
    }

    // op_Subtraction(System.TimeSpan,System.TimeSpan).
    static function m_f48b2be8ad9e64a7(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): x_50b9baa0e255aed1
        requires InInt64Range(TimeSpanTicksOf(t1) as int - TimeSpanTicksOf(t2) as int)
    {
        TimeSpanOf(TimeSpanTicksOf(t1) as int - TimeSpanTicksOf(t2) as int)
    }

    // op_UnaryNegation(System.TimeSpan).
    static function m_5bb67cc5f2bdcf71(t: x_50b9baa0e255aed1): x_50b9baa0e255aed1
        requires InInt64Range(-(TimeSpanTicksOf(t) as int))
    {
        TimeSpanOf(-(TimeSpanTicksOf(t) as int))
    }

    // op_UnaryPlus(System.TimeSpan).
    static function m_a54e8b649e490064(t: x_50b9baa0e255aed1): x_50b9baa0e255aed1
    {
        t
    }

    // op_Equality(System.TimeSpan,System.TimeSpan).
    static function m_721e1005e4c9b666(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        t1 == t2
    }

    // op_Inequality(System.TimeSpan,System.TimeSpan).
    static function m_560e98c96796c088(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        t1 != t2
    }

    // op_LessThan(System.TimeSpan,System.TimeSpan).
    static function m_b83337d356d693a5(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        TimeSpanTicksOf(t1) < TimeSpanTicksOf(t2)
    }

    // op_LessThanOrEqual(System.TimeSpan,System.TimeSpan).
    static function m_4bf9166922e68839(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        TimeSpanTicksOf(t1) <= TimeSpanTicksOf(t2)
    }

    // op_GreaterThan(System.TimeSpan,System.TimeSpan).
    static function m_d85c4be16e0e2849(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        TimeSpanTicksOf(t1) > TimeSpanTicksOf(t2)
    }

    // op_GreaterThanOrEqual(System.TimeSpan,System.TimeSpan).
    static function m_c810383888c9fc68(t1: x_50b9baa0e255aed1, t2: x_50b9baa0e255aed1): bool
    {
        TimeSpanTicksOf(t1) >= TimeSpanTicksOf(t2)
    }
}

function TimeSpanOf(ticks: int): x_50b9baa0e255aed1
    requires InInt64Range(ticks)
{
    if ticks == 0 then y_50b9baa0e255aed1 else TimeSpanValue(ticks as int64)
}

// The limits of TimeSpan.TotalMilliseconds.
function MaxTotalMilliseconds(): float64
{
    Literal64(922337203685477.0, 922337203685477, 0)
}

function MinTotalMilliseconds(): float64
{
    Literal64(-922337203685477.0, -922337203685477, 0)
}

function TimeSpanTicksOf(t: x_50b9baa0e255aed1): int64
{
    if t.TimeSpanValue? then t.TimeSpanTicks else 0
}

function CompareInts(x: int, y: int): int32
{
    if x < y then -1 else if x > y then 1 else 0
}

// System.DateTime: a number of ticks from 0001-01-01. Its kind is not represented, since the comparisons of .NET ignore it.
datatype x_7d4b21149df25fe7 = y_7d4b21149df25fe7 | DateTimeValue(DateTimeTicks: DateTimeTicks)
{
    // #ctor(System.Int64): ArgumentOutOfRangeException, thrown for ticks out of range, is a precondition.
    static method n_50b95e45f951d7e0(ticks: int64) returns (result: x_7d4b21149df25fe7)
        requires 0 <= ticks as int <= MaxDateTimeTicks
        ensures result == DateTimeOf(ticks as int)
    {
        result := DateTimeOf(ticks as int);
    }

    // #ctor(System.Int32,System.Int32,System.Int32): ArgumentOutOfRangeException, thrown for a date that doesn't exist, is a precondition.
    static method n_8c1930ca57461ae3(year: int32, month: int32, day: int32) returns (result: x_7d4b21149df25fe7)
        requires IsValidDate(year as int, month as int, day as int)
        ensures result == DateTimeOf(DaysFromCivil(year as int, month as int, day as int) * TicksPerDay)
        ensures result.m_9ab9fbf23fe5857b() == year && result.m_a91a9c093505361d() == month && result.m_7a67a7bcb2a9941e() == day
    {
        CivilRoundTrip(year as int, month as int, day as int);
        result := DateTimeOf(DaysFromCivil(year as int, month as int, day as int) * TicksPerDay);
    }

    // #ctor(System.Int32,System.Int32,System.Int32,System.Int32,System.Int32,System.Int32).
    static method n_a8a6d44799d81689(year: int32, month: int32, day: int32, hour: int32, minute: int32, second: int32) returns (result: x_7d4b21149df25fe7)
        requires IsValidDate(year as int, month as int, day as int)
        requires 0 <= hour < 24 && 0 <= minute < 60 && 0 <= second < 60
        ensures result == DateTimeOf(DaysFromCivil(year as int, month as int, day as int) * TicksPerDay + hour as int * TicksPerHour + minute as int * TicksPerMinute + second as int * TicksPerSecond)
    {
        result := DateTimeOf(DaysFromCivil(year as int, month as int, day as int) * TicksPerDay + hour as int * TicksPerHour + minute as int * TicksPerMinute + second as int * TicksPerSecond);
    }

    // get_Now: the current local time.
    static method {:axiom} m_ae22b94fd0a3b2f3() returns (result: x_7d4b21149df25fe7)
        modifies (iset o: object {:nowarn} | true)

    // get_UtcNow.
    static method {:axiom} m_6e399c4f6e7d8f63() returns (result: x_7d4b21149df25fe7)
        modifies (iset o: object {:nowarn} | true)

    // get_Today: the current local date, at midnight.
    static method {:axiom} m_57fead48cd54969d() returns (result: x_7d4b21149df25fe7)
        modifies (iset o: object {:nowarn} | true)
        ensures DateTimeTicksOf(result) as int % TicksPerDay == 0

    // IsLeapYear(System.Int32): ArgumentOutOfRangeException, thrown for a year out of range, is a precondition.
    static function m_3f03e6c886d64e2e(year: int32): bool
        requires 1 <= year <= 9999
    {
        IsLeapYear(year as int)
    }

    // DaysInMonth(System.Int32,System.Int32).
    static function m_5d7ce5e7fbb5e09c(year: int32, month: int32): int32
        requires 1 <= year <= 9999 && 1 <= month <= 12
    {
        DaysInMonth(year as int, month as int) as int32
    }

    // get_Ticks.
    function m_1ecbaa87f69d4792(): int64
    {
        DateTimeTicksOf(this)
    }

    // get_Year.
    function m_9ab9fbf23fe5857b(): int32
    {
        YearOfDay(DateTimeTicksOf(this) as int / TicksPerDay) as int32
    }

    // get_Month.
    function m_a91a9c093505361d(): int32
    {
        MonthOfDay(DateTimeTicksOf(this) as int / TicksPerDay) as int32
    }

    // get_Day.
    function m_7a67a7bcb2a9941e(): int32
    {
        DayOfDay(DateTimeTicksOf(this) as int / TicksPerDay) as int32
    }

    // get_Hour.
    function m_37606c14f08461eb(): int32
    {
        (DateTimeTicksOf(this) as int / TicksPerHour % 24) as int32
    }

    // get_Minute.
    function m_84bbca5186ac963a(): int32
    {
        (DateTimeTicksOf(this) as int / TicksPerMinute % 60) as int32
    }

    // get_Second.
    function m_186829f687b966f6(): int32
    {
        (DateTimeTicksOf(this) as int / TicksPerSecond % 60) as int32
    }

    // get_Millisecond.
    function m_443f7dc29ae0de3a(): int32
    {
        (DateTimeTicksOf(this) as int / TicksPerMillisecond % 1000) as int32
    }

    // get_Date.
    function m_10a574b4710e95bb(): x_7d4b21149df25fe7
    {
        DateTimeOf(DateTimeTicksOf(this) as int - DateTimeTicksOf(this) as int % TicksPerDay)
    }

    // get_TimeOfDay.
    function m_20b6b2cd1e334733(): x_50b9baa0e255aed1
    {
        TimeSpanOf(DateTimeTicksOf(this) as int % TicksPerDay)
    }

    // Add(System.TimeSpan): ArgumentOutOfRangeException, thrown for a result out of range, is a precondition.
    function m_c03fcc4f29eb7b73(value: x_50b9baa0e255aed1): x_7d4b21149df25fe7
        requires 0 <= DateTimeTicksOf(this) as int + TimeSpanTicksOf(value) as int <= MaxDateTimeTicks
    {
        DateTimeOf(DateTimeTicksOf(this) as int + TimeSpanTicksOf(value) as int)
    }

    // AddTicks(System.Int64).
    function m_6caed9ae077e2b98(value: int64): x_7d4b21149df25fe7
        requires 0 <= DateTimeTicksOf(this) as int + value as int <= MaxDateTimeTicks
    {
        DateTimeOf(DateTimeTicksOf(this) as int + value as int)
    }

    // Subtract(System.TimeSpan).
    function m_8c10c927e31df46b(value: x_50b9baa0e255aed1): x_7d4b21149df25fe7
        requires 0 <= DateTimeTicksOf(this) as int - TimeSpanTicksOf(value) as int <= MaxDateTimeTicks
    {
        DateTimeOf(DateTimeTicksOf(this) as int - TimeSpanTicksOf(value) as int)
    }

    // Subtract(System.DateTime).
    function m_57c34e768a09782a(value: x_7d4b21149df25fe7): x_50b9baa0e255aed1
    {
        TimeSpanOf(DateTimeTicksOf(this) as int - DateTimeTicksOf(value) as int)
    }

    // Compare(System.DateTime,System.DateTime).
    static function m_3fc9760d829a7c34(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): int32
    {
        CompareInts(DateTimeTicksOf(t1) as int, DateTimeTicksOf(t2) as int)
    }

    // CompareTo(System.DateTime).
    function m_61b256bd0290b9a5(value: x_7d4b21149df25fe7): int32
    {
        CompareInts(DateTimeTicksOf(this) as int, DateTimeTicksOf(value) as int)
    }

    // Equals(System.DateTime).
    function m_29746c64967d6c56(value: x_7d4b21149df25fe7): bool
    {
        this == value
    }

    // Equals(System.DateTime,System.DateTime).
    static function m_25b48ef343aebc8b(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): bool
    {
        t1 == t2
    }

    // op_Addition(System.DateTime,System.TimeSpan).
    static function m_468eb1a3f6814bd1(d: x_7d4b21149df25fe7, t: x_50b9baa0e255aed1): x_7d4b21149df25fe7
        requires 0 <= DateTimeTicksOf(d) as int + TimeSpanTicksOf(t) as int <= MaxDateTimeTicks
    {
        DateTimeOf(DateTimeTicksOf(d) as int + TimeSpanTicksOf(t) as int)
    }

    // op_Subtraction(System.DateTime,System.DateTime).
    static function m_35c4bb5a707c63af(d1: x_7d4b21149df25fe7, d2: x_7d4b21149df25fe7): x_50b9baa0e255aed1
    {
        TimeSpanOf(DateTimeTicksOf(d1) as int - DateTimeTicksOf(d2) as int)
    }

    // op_Subtraction(System.DateTime,System.TimeSpan).
    static function m_8660138c5794cbda(d: x_7d4b21149df25fe7, t: x_50b9baa0e255aed1): x_7d4b21149df25fe7
        requires 0 <= DateTimeTicksOf(d) as int - TimeSpanTicksOf(t) as int <= MaxDateTimeTicks
    {
        DateTimeOf(DateTimeTicksOf(d) as int - TimeSpanTicksOf(t) as int)
    }

    // op_Equality(System.DateTime,System.DateTime).
    static function m_00689f3f25cf9a94(d1: x_7d4b21149df25fe7, d2: x_7d4b21149df25fe7): bool
    {
        d1 == d2
    }

    // op_Inequality(System.DateTime,System.DateTime).
    static function m_573b029e74bb3e0d(d1: x_7d4b21149df25fe7, d2: x_7d4b21149df25fe7): bool
    {
        d1 != d2
    }

    // op_LessThan(System.DateTime,System.DateTime).
    static function m_b96a8c427167ec41(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): bool
    {
        DateTimeTicksOf(t1) < DateTimeTicksOf(t2)
    }

    // op_LessThanOrEqual(System.DateTime,System.DateTime).
    static function m_30402fc0cdfbddca(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): bool
    {
        DateTimeTicksOf(t1) <= DateTimeTicksOf(t2)
    }

    // op_GreaterThan(System.DateTime,System.DateTime).
    static function m_c18fbf46836abb61(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): bool
    {
        DateTimeTicksOf(t1) > DateTimeTicksOf(t2)
    }

    // op_GreaterThanOrEqual(System.DateTime,System.DateTime).
    static function m_8ea9fc7c22593da1(t1: x_7d4b21149df25fe7, t2: x_7d4b21149df25fe7): bool
    {
        DateTimeTicksOf(t1) >= DateTimeTicksOf(t2)
    }
}

function DateTimeOf(ticks: int): x_7d4b21149df25fe7
    requires 0 <= ticks <= MaxDateTimeTicks
{
    if ticks == 0 then y_7d4b21149df25fe7 else DateTimeValue(ticks as int64)
}

function DateTimeTicksOf(d: x_7d4b21149df25fe7): int64
    ensures 0 <= DateTimeTicksOf(d) as int <= MaxDateTimeTicks
{
    if d.DateTimeValue? then d.DateTimeTicks else 0
}

// System.DateOnly: a day number from 0001-01-01.
datatype x_41b69b11a88db097 = y_41b69b11a88db097 | DateOnlyValue(DateOnlyDay: DayNumber)
{
    // #ctor(System.Int32,System.Int32,System.Int32): ArgumentOutOfRangeException, thrown for a date that doesn't exist, is a precondition.
    static method n_731ce0a690adbcfd(year: int32, month: int32, day: int32) returns (result: x_41b69b11a88db097)
        requires IsValidDate(year as int, month as int, day as int)
        ensures result == DateOnlyOf(DaysFromCivil(year as int, month as int, day as int))
        ensures result.m_9ab9fbf23fe5857b() == year && result.m_a91a9c093505361d() == month && result.m_7a67a7bcb2a9941e() == day
    {
        CivilRoundTrip(year as int, month as int, day as int);
        result := DateOnlyOf(DaysFromCivil(year as int, month as int, day as int));
    }

    // FromDayNumber(System.Int32).
    static function m_bd93d979754c440d(dayNumber: int32): x_41b69b11a88db097
        requires 0 <= dayNumber as int <= MaxDayNumber
    {
        DateOnlyOf(dayNumber as int)
    }

    // get_DayNumber.
    function m_81258ce6490b36ff(): int32
    {
        DateOnlyDayOf(this)
    }

    // get_Year.
    function m_9ab9fbf23fe5857b(): int32
    {
        YearOfDay(DateOnlyDayOf(this) as int) as int32
    }

    // get_Month.
    function m_a91a9c093505361d(): int32
    {
        MonthOfDay(DateOnlyDayOf(this) as int) as int32
    }

    // get_Day.
    function m_7a67a7bcb2a9941e(): int32
    {
        DayOfDay(DateOnlyDayOf(this) as int) as int32
    }

    // AddDays(System.Int32): ArgumentOutOfRangeException, thrown for a result out of range, is a precondition.
    function m_395d7005c716948b(value: int32): x_41b69b11a88db097
        requires 0 <= DateOnlyDayOf(this) as int + value as int <= MaxDayNumber
    {
        DateOnlyOf(DateOnlyDayOf(this) as int + value as int)
    }

    // CompareTo(System.DateOnly).
    function m_5d8c1ddeeea32c2a(value: x_41b69b11a88db097): int32
    {
        CompareInts(DateOnlyDayOf(this) as int, DateOnlyDayOf(value) as int)
    }

    // Equals(System.DateOnly).
    function m_d2e6f6dfdeb7ddcb(value: x_41b69b11a88db097): bool
    {
        this == value
    }

    // op_Equality(System.DateOnly,System.DateOnly).
    static function m_f581a5e43476cdef(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        left == right
    }

    // op_Inequality(System.DateOnly,System.DateOnly).
    static function m_9b53c280d54a012e(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        left != right
    }

    // op_LessThan(System.DateOnly,System.DateOnly).
    static function m_3c2709fa932a2122(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        DateOnlyDayOf(left) < DateOnlyDayOf(right)
    }

    // op_LessThanOrEqual(System.DateOnly,System.DateOnly).
    static function m_c3deb8c0af60d326(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        DateOnlyDayOf(left) <= DateOnlyDayOf(right)
    }

    // op_GreaterThan(System.DateOnly,System.DateOnly).
    static function m_ed8d3d1ef2f9483d(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        DateOnlyDayOf(left) > DateOnlyDayOf(right)
    }

    // op_GreaterThanOrEqual(System.DateOnly,System.DateOnly).
    static function m_9bd0ca032e8c44da(left: x_41b69b11a88db097, right: x_41b69b11a88db097): bool
    {
        DateOnlyDayOf(left) >= DateOnlyDayOf(right)
    }
}

function DateOnlyOf(dayNumber: int): x_41b69b11a88db097
    requires 0 <= dayNumber <= MaxDayNumber
{
    if dayNumber == 0 then y_41b69b11a88db097 else DateOnlyValue(dayNumber as int32)
}

function DateOnlyDayOf(d: x_41b69b11a88db097): int32
    ensures 0 <= DateOnlyDayOf(d) as int <= MaxDayNumber
{
    if d.DateOnlyValue? then d.DateOnlyDay else 0
}

// System.TimeOnly: a number of ticks from midnight, less than a day. Its arithmetic wraps around midnight.
datatype x_8db9ce457ab308b4 = y_8db9ce457ab308b4 | TimeOnlyValue(TimeOnlyTicks: TimeOnlyTicks)
{
    // #ctor(System.Int64): ArgumentOutOfRangeException, thrown for ticks out of range, is a precondition.
    static method n_5c240eda65324694(ticks: int64) returns (result: x_8db9ce457ab308b4)
        requires 0 <= ticks as int < TicksPerDay
        ensures result == TimeOnlyOf(ticks as int)
    {
        result := TimeOnlyOf(ticks as int);
    }

    // #ctor(System.Int32,System.Int32).
    static method n_e8238d383c1265f0(hour: int32, minute: int32) returns (result: x_8db9ce457ab308b4)
        requires 0 <= hour < 24 && 0 <= minute < 60
        ensures result == TimeOnlyOf(hour as int * TicksPerHour + minute as int * TicksPerMinute)
    {
        result := TimeOnlyOf(hour as int * TicksPerHour + minute as int * TicksPerMinute);
    }

    // #ctor(System.Int32,System.Int32,System.Int32).
    static method n_1c24038818aff19b(hour: int32, minute: int32, second: int32) returns (result: x_8db9ce457ab308b4)
        requires 0 <= hour < 24 && 0 <= minute < 60 && 0 <= second < 60
        ensures result == TimeOnlyOf(hour as int * TicksPerHour + minute as int * TicksPerMinute + second as int * TicksPerSecond)
    {
        result := TimeOnlyOf(hour as int * TicksPerHour + minute as int * TicksPerMinute + second as int * TicksPerSecond);
    }

    // get_Ticks.
    function m_1ecbaa87f69d4792(): int64
    {
        TimeOnlyTicksOf(this)
    }

    // get_Hour.
    function m_37606c14f08461eb(): int32
    {
        (TimeOnlyTicksOf(this) as int / TicksPerHour) as int32
    }

    // get_Minute.
    function m_84bbca5186ac963a(): int32
    {
        (TimeOnlyTicksOf(this) as int / TicksPerMinute % 60) as int32
    }

    // get_Second.
    function m_186829f687b966f6(): int32
    {
        (TimeOnlyTicksOf(this) as int / TicksPerSecond % 60) as int32
    }

    // get_Millisecond.
    function m_443f7dc29ae0de3a(): int32
    {
        (TimeOnlyTicksOf(this) as int / TicksPerMillisecond % 1000) as int32
    }

    // Add(System.TimeSpan).
    function m_c03fcc4f29eb7b73(value: x_50b9baa0e255aed1): x_8db9ce457ab308b4
    {
        TimeOnlyOf((TimeOnlyTicksOf(this) as int + TimeSpanTicksOf(value) as int) % TicksPerDay)
    }

    // IsBetween(System.TimeOnly,System.TimeOnly): the range wraps around midnight when start is after end.
    function m_4b1f3198896f4777(start: x_8db9ce457ab308b4, end: x_8db9ce457ab308b4): bool
    {
        var Ticks := TimeOnlyTicksOf(this);
        if TimeOnlyTicksOf(start) <= TimeOnlyTicksOf(end)
        then TimeOnlyTicksOf(start) <= Ticks < TimeOnlyTicksOf(end)
        else Ticks >= TimeOnlyTicksOf(start) || Ticks < TimeOnlyTicksOf(end)
    }

    // CompareTo(System.TimeOnly).
    function m_8e11cae8ae959021(value: x_8db9ce457ab308b4): int32
    {
        CompareInts(TimeOnlyTicksOf(this) as int, TimeOnlyTicksOf(value) as int)
    }

    // Equals(System.TimeOnly).
    function m_dc8294460a16e4ad(value: x_8db9ce457ab308b4): bool
    {
        this == value
    }

    // op_Subtraction(System.TimeOnly,System.TimeOnly): the time elapsed from t2 to t1, wrapping around midnight.
    static function m_4f8dfb8ef447c5e1(t1: x_8db9ce457ab308b4, t2: x_8db9ce457ab308b4): x_50b9baa0e255aed1
    {
        TimeSpanOf((TimeOnlyTicksOf(t1) as int - TimeOnlyTicksOf(t2) as int) % TicksPerDay)
    }

    // op_Equality(System.TimeOnly,System.TimeOnly).
    static function m_f560b59ea3f5de0c(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        left == right
    }

    // op_Inequality(System.TimeOnly,System.TimeOnly).
    static function m_11e911fb892ce64b(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        left != right
    }

    // op_LessThan(System.TimeOnly,System.TimeOnly).
    static function m_cff10cf100ae53df(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        TimeOnlyTicksOf(left) < TimeOnlyTicksOf(right)
    }

    // op_LessThanOrEqual(System.TimeOnly,System.TimeOnly).
    static function m_e58a15f5922135df(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        TimeOnlyTicksOf(left) <= TimeOnlyTicksOf(right)
    }

    // op_GreaterThan(System.TimeOnly,System.TimeOnly).
    static function m_2dd411b4a70979da(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        TimeOnlyTicksOf(left) > TimeOnlyTicksOf(right)
    }

    // op_GreaterThanOrEqual(System.TimeOnly,System.TimeOnly).
    static function m_cb016a0096d85a9c(left: x_8db9ce457ab308b4, right: x_8db9ce457ab308b4): bool
    {
        TimeOnlyTicksOf(left) >= TimeOnlyTicksOf(right)
    }
}

function TimeOnlyOf(ticks: int): x_8db9ce457ab308b4
    requires 0 <= ticks < TicksPerDay
{
    if ticks == 0 then y_8db9ce457ab308b4 else TimeOnlyValue(ticks as int64)
}

function TimeOnlyTicksOf(t: x_8db9ce457ab308b4): int64
    ensures 0 <= TimeOnlyTicksOf(t) as int < TicksPerDay
{
    if t.TimeOnlyValue? then t.TimeOnlyTicks else 0
}

// The Gregorian calendar of DateTime and DateOnly, from 0001-01-01, day 0, to 9999-12-31, day MaxDayNumber.
predicate IsLeapYear(year: int)
{
    year % 4 == 0 && (year % 100 != 0 || year % 400 == 0)
}

function DaysInMonth(year: int, month: int): int
    requires 1 <= month <= 12
    ensures 28 <= DaysInMonth(year, month) <= 31
{
    if month == 2 then (if IsLeapYear(year) then 29 else 28)
    else if month == 4 || month == 6 || month == 9 || month == 11 then 30
    else 31
}

predicate IsValidDate(year: int, month: int, day: int)
{
    1 <= year <= 9999 && 1 <= month <= 12 && 1 <= day <= DaysInMonth(year, month)
}

// The days before the first day of a month of a year.
function DaysBeforeMonth(year: int, month: int): int
    requires 1 <= month <= 12
    ensures 0 <= DaysBeforeMonth(year, month) <= 31 * (month - 1)
    decreases month
{
    if month == 1 then 0 else DaysBeforeMonth(year, month - 1) + DaysInMonth(year, month - 1)
}

// The day number of a date, from 0001-01-01.
function DaysFromCivil(year: int, month: int, day: int): int
    requires IsValidDate(year, month, day)
    ensures 0 <= DaysFromCivil(year, month, day) <= MaxDayNumber
{
    var PreviousYears := year - 1;
    var Days := PreviousYears * 365 + PreviousYears / 4 - PreviousYears / 100 + PreviousYears / 400 + DaysBeforeMonth(year, month) + day - 1;
    assume {:axiom} 0 <= Days <= MaxDayNumber;
    Days
}

// The year, month and day of a day number: the inverse of DaysFromCivil, stated by CivilRoundTrip.
function {:axiom} YearOfDay(dayNumber: int): int
    ensures 1 <= YearOfDay(dayNumber) <= 9999

function {:axiom} MonthOfDay(dayNumber: int): int
    ensures 1 <= MonthOfDay(dayNumber) <= 12

function {:axiom} DayOfDay(dayNumber: int): int
    ensures 1 <= DayOfDay(dayNumber) <= 31

lemma {:axiom} CivilRoundTrip(year: int, month: int, day: int)
    requires IsValidDate(year, month, day)
    ensures YearOfDay(DaysFromCivil(year, month, day)) == year
    ensures MonthOfDay(DaysFromCivil(year, month, day)) == month
    ensures DayOfDay(DaysFromCivil(year, month, day)) == day
