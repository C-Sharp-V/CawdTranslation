// The integer types of C#, and char16, a UTF-16 code unit (see the Types section of the translation library specification).
// Their bitwise, shift and truncation functions compute the C# operators on the two's complement representation of their operands, through the
// bitvector type of the same number of bits (see the Bitwise and Shift Operators and Checked and Unchecked Expressions sections).

newtype int8 = x: int | -0x80 <= x < 0x80
newtype uint8 = x: int | 0 <= x < 0x100
newtype int16 = x: int | -0x8000 <= x < 0x8000
newtype uint16 = x: int | 0 <= x < 0x1_0000
newtype int32 = x: int | -0x8000_0000 <= x < 0x8000_0000
{
    // ToString(System.IFormatProvider), a framework function that reads no mutable state.
    function {:axiom} m_70b38580c3a59ad3(provider: i_225e07c33dd09926?): t_ea6d3ad5882a4b9b

    // CompareTo(System.Int32): only the sign of the result is specified, as .NET documents it.
    function {:axiom} m_e374a84fa280a653(value: int32): int32
        ensures this < value ==> m_e374a84fa280a653(value) < 0
        ensures this == value ==> m_e374a84fa280a653(value) == 0
        ensures this > value ==> m_e374a84fa280a653(value) > 0

    // TryParse(System.String,System.Globalization.NumberStyles,System.IFormatProvider,System.Int32@): the out parameter is a return value of the method.
    // ArgumentException, for a style that is not valid for an integer, is a precondition. The result is specified for NumberStyles.None, which accepts only
    // ASCII digits, whatever the culture of the provider.
    static method {:axiom} m_6a60beeeef38a800(s: t_ea6d3ad5882a4b9b?, style: u_9aef535b115ecba8, provider: i_225e07c33dd09926?) returns (result: bool, value: int32)
        requires IsIntegerNumberStyle(style)
        ensures !result ==> value == 0
        ensures style == 0 ==> result == IsDecimalInt32(StringCharacters(s))
        ensures style == 0 && result ==> value as int == DecimalValue(DecimalDigits(StringCharacters(s)))

    // TryParse(System.ReadOnlySpan{System.Char},System.Globalization.NumberStyles,System.IFormatProvider,System.Int32@), as for a string.
    static method {:axiom} m_8db9ab6ad41cfb43(s: e_3cfbd306079e2535<char16>, style: u_9aef535b115ecba8, provider: i_225e07c33dd09926?) returns (result: bool, value: int32)
        requires IsIntegerNumberStyle(style)
        ensures !result ==> value == 0
        ensures style == 0 ==> result == IsDecimalInt32(s.Elements())
        ensures style == 0 && result ==> value as int == DecimalValue(DecimalDigits(s.Elements()))
}
newtype uint32 = x: int | 0 <= x < 0x1_0000_0000
newtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000
newtype uint64 = x: int | 0 <= x < 0x1_0000_0000_0000_0000
newtype char16 = x: int | 0 <= x < 0x1_0000
{
    // IsAsciiDigit(System.Char): '0' to '9'.
    static function m_c318324ad41bca13(c: char16): bool
    {
        0x30 <= c <= 0x39
    }

    // IsAsciiLetterOrDigit(System.Char): '0' to '9', 'A' to 'Z' and 'a' to 'z'.
    static function m_0b8177e9d346146a(c: char16): bool
    {
        (0x30 <= c <= 0x39) || (0x41 <= c <= 0x5A) || (0x61 <= c <= 0x7A)
    }

    // IsWhiteSpace(System.Char) (see IsWhiteSpaceCharacter in the model of String).
    static function m_dfd45c3053b1d64e(c: char16): bool
    {
        IsWhiteSpaceCharacter(c)
    }

    // GetUnicodeCategory(System.Char): the category of an ASCII character, and a member of the enum, not specified, for another code unit.
    static function m_ca76801aa647e3cb(c: char16): u_f0100106b5744417
    {
        if c < 0x80 then AsciiUnicodeCategory(c) else UnspecifiedUnicodeCategory(c)
    }
}

function ToBits_int8(x: int8): bv8 { (if x < 0 then x as int + 0x100 else x as int) as bv8 }

function FromBits_int8(b: bv8): int8 { if b as int < 0x80 then b as int as int8 else (b as int - 0x100) as int8 }

function BitAnd_int8(x: int8, y: int8): int8 { FromBits_int8(ToBits_int8(x) & ToBits_int8(y)) }

function BitOr_int8(x: int8, y: int8): int8 { FromBits_int8(ToBits_int8(x) | ToBits_int8(y)) }

function BitXor_int8(x: int8, y: int8): int8 { FromBits_int8(ToBits_int8(x) ^ ToBits_int8(y)) }

function BitNot_int8(x: int8): int8 { FromBits_int8(!ToBits_int8(x)) }

function Wrap_int8(x: int): int8 { var m := x % 0x100; if m < 0x80 then m as int8 else (m - 0x100) as int8 }

function ToBits_uint8(x: uint8): bv8 { x as bv8 }

function FromBits_uint8(b: bv8): uint8 { b as int as uint8 }

function BitAnd_uint8(x: uint8, y: uint8): uint8 { FromBits_uint8(ToBits_uint8(x) & ToBits_uint8(y)) }

function BitOr_uint8(x: uint8, y: uint8): uint8 { FromBits_uint8(ToBits_uint8(x) | ToBits_uint8(y)) }

function BitXor_uint8(x: uint8, y: uint8): uint8 { FromBits_uint8(ToBits_uint8(x) ^ ToBits_uint8(y)) }

function BitNot_uint8(x: uint8): uint8 { FromBits_uint8(!ToBits_uint8(x)) }

function Wrap_uint8(x: int): uint8 { (x % 0x100) as uint8 }

function ToBits_int16(x: int16): bv16 { (if x < 0 then x as int + 0x1_0000 else x as int) as bv16 }

function FromBits_int16(b: bv16): int16 { if b as int < 0x8000 then b as int as int16 else (b as int - 0x1_0000) as int16 }

function BitAnd_int16(x: int16, y: int16): int16 { FromBits_int16(ToBits_int16(x) & ToBits_int16(y)) }

function BitOr_int16(x: int16, y: int16): int16 { FromBits_int16(ToBits_int16(x) | ToBits_int16(y)) }

function BitXor_int16(x: int16, y: int16): int16 { FromBits_int16(ToBits_int16(x) ^ ToBits_int16(y)) }

function BitNot_int16(x: int16): int16 { FromBits_int16(!ToBits_int16(x)) }

function Wrap_int16(x: int): int16 { var m := x % 0x1_0000; if m < 0x8000 then m as int16 else (m - 0x1_0000) as int16 }

function ToBits_uint16(x: uint16): bv16 { x as bv16 }

function FromBits_uint16(b: bv16): uint16 { b as int as uint16 }

function BitAnd_uint16(x: uint16, y: uint16): uint16 { FromBits_uint16(ToBits_uint16(x) & ToBits_uint16(y)) }

function BitOr_uint16(x: uint16, y: uint16): uint16 { FromBits_uint16(ToBits_uint16(x) | ToBits_uint16(y)) }

function BitXor_uint16(x: uint16, y: uint16): uint16 { FromBits_uint16(ToBits_uint16(x) ^ ToBits_uint16(y)) }

function BitNot_uint16(x: uint16): uint16 { FromBits_uint16(!ToBits_uint16(x)) }

function Wrap_uint16(x: int): uint16 { (x % 0x1_0000) as uint16 }

function ToBits_int32(x: int32): bv32 { (if x < 0 then x as int + 0x1_0000_0000 else x as int) as bv32 }

function FromBits_int32(b: bv32): int32 { if b as int < 0x8000_0000 then b as int as int32 else (b as int - 0x1_0000_0000) as int32 }

function BitAnd_int32(x: int32, y: int32): int32 { FromBits_int32(ToBits_int32(x) & ToBits_int32(y)) }

function BitOr_int32(x: int32, y: int32): int32 { FromBits_int32(ToBits_int32(x) | ToBits_int32(y)) }

function BitXor_int32(x: int32, y: int32): int32 { FromBits_int32(ToBits_int32(x) ^ ToBits_int32(y)) }

function BitNot_int32(x: int32): int32 { FromBits_int32(!ToBits_int32(x)) }

function Wrap_int32(x: int): int32 { var m := x % 0x1_0000_0000; if m < 0x8000_0000 then m as int32 else (m - 0x1_0000_0000) as int32 }

function ShiftLeft_int32(x: int32, count: int32): int32 { FromBits_int32(ToBits_int32(x) << (count as int % 32)) }

function ShiftRight_int32(x: int32, count: int32): int32 { if x < 0 then FromBits_int32(!(!ToBits_int32(x) >> (count as int % 32))) else FromBits_int32(ToBits_int32(x) >> (count as int % 32)) }

function UnsignedShiftRight_int32(x: int32, count: int32): int32 { FromBits_int32(ToBits_int32(x) >> (count as int % 32)) }

function ToBits_uint32(x: uint32): bv32 { x as bv32 }

function FromBits_uint32(b: bv32): uint32 { b as int as uint32 }

function BitAnd_uint32(x: uint32, y: uint32): uint32 { FromBits_uint32(ToBits_uint32(x) & ToBits_uint32(y)) }

function BitOr_uint32(x: uint32, y: uint32): uint32 { FromBits_uint32(ToBits_uint32(x) | ToBits_uint32(y)) }

function BitXor_uint32(x: uint32, y: uint32): uint32 { FromBits_uint32(ToBits_uint32(x) ^ ToBits_uint32(y)) }

function BitNot_uint32(x: uint32): uint32 { FromBits_uint32(!ToBits_uint32(x)) }

function Wrap_uint32(x: int): uint32 { (x % 0x1_0000_0000) as uint32 }

function ShiftLeft_uint32(x: uint32, count: int32): uint32 { FromBits_uint32(ToBits_uint32(x) << (count as int % 32)) }

function ShiftRight_uint32(x: uint32, count: int32): uint32 { FromBits_uint32(ToBits_uint32(x) >> (count as int % 32)) }

function UnsignedShiftRight_uint32(x: uint32, count: int32): uint32 { FromBits_uint32(ToBits_uint32(x) >> (count as int % 32)) }

function ToBits_int64(x: int64): bv64 { (if x < 0 then x as int + 0x1_0000_0000_0000_0000 else x as int) as bv64 }

function FromBits_int64(b: bv64): int64 { if b as int < 0x8000_0000_0000_0000 then b as int as int64 else (b as int - 0x1_0000_0000_0000_0000) as int64 }

function BitAnd_int64(x: int64, y: int64): int64 { FromBits_int64(ToBits_int64(x) & ToBits_int64(y)) }

function BitOr_int64(x: int64, y: int64): int64 { FromBits_int64(ToBits_int64(x) | ToBits_int64(y)) }

function BitXor_int64(x: int64, y: int64): int64 { FromBits_int64(ToBits_int64(x) ^ ToBits_int64(y)) }

function BitNot_int64(x: int64): int64 { FromBits_int64(!ToBits_int64(x)) }

function Wrap_int64(x: int): int64 { var m := x % 0x1_0000_0000_0000_0000; if m < 0x8000_0000_0000_0000 then m as int64 else (m - 0x1_0000_0000_0000_0000) as int64 }

function ShiftLeft_int64(x: int64, count: int32): int64 { FromBits_int64(ToBits_int64(x) << (count as int % 64)) }

function ShiftRight_int64(x: int64, count: int32): int64 { if x < 0 then FromBits_int64(!(!ToBits_int64(x) >> (count as int % 64))) else FromBits_int64(ToBits_int64(x) >> (count as int % 64)) }

function UnsignedShiftRight_int64(x: int64, count: int32): int64 { FromBits_int64(ToBits_int64(x) >> (count as int % 64)) }

function ToBits_uint64(x: uint64): bv64 { x as bv64 }

function FromBits_uint64(b: bv64): uint64 { b as int as uint64 }

function BitAnd_uint64(x: uint64, y: uint64): uint64 { FromBits_uint64(ToBits_uint64(x) & ToBits_uint64(y)) }

function BitOr_uint64(x: uint64, y: uint64): uint64 { FromBits_uint64(ToBits_uint64(x) | ToBits_uint64(y)) }

function BitXor_uint64(x: uint64, y: uint64): uint64 { FromBits_uint64(ToBits_uint64(x) ^ ToBits_uint64(y)) }

function BitNot_uint64(x: uint64): uint64 { FromBits_uint64(!ToBits_uint64(x)) }

function Wrap_uint64(x: int): uint64 { (x % 0x1_0000_0000_0000_0000) as uint64 }

function ShiftLeft_uint64(x: uint64, count: int32): uint64 { FromBits_uint64(ToBits_uint64(x) << (count as int % 64)) }

function ShiftRight_uint64(x: uint64, count: int32): uint64 { FromBits_uint64(ToBits_uint64(x) >> (count as int % 64)) }

function UnsignedShiftRight_uint64(x: uint64, count: int32): uint64 { FromBits_uint64(ToBits_uint64(x) >> (count as int % 64)) }

function Wrap_char16(x: int): char16 { (x % 0x1_0000) as char16 }
