// System.Guid: a datatype whose y_ constructor without fields is the default value, Guid.Empty, and whose other constructor holds the 128 bits of a GUID
// that is not empty, so that each value has one representation (see TimeTypes.dfy). Only its equality is specified: the bits that a string or NewGuid
// give are not.

const GuidLimit: int := 0x1_0000_0000_0000_0000_0000_0000_0000_0000

type NonZeroGuidBits = x: int | 0 < x < GuidLimit witness 1

datatype x_82e661ec87fd7377 = y_82e661ec87fd7377 | GuidValue(GuidBits: NonZeroGuidBits)
{
    // #ctor(System.String): its contract documents no exception, so it cannot throw (see the Throwing Methods section).
    static method {:axiom} n_0cbf98b618f5d2d6(g: t_ea6d3ad5882a4b9b) returns (result: x_82e661ec87fd7377)
        modifies (iset o: object {:nowarn} | true)

    // NewGuid.
    static method {:axiom} m_5dcc65e5d22f5450() returns (result: x_82e661ec87fd7377)
        modifies (iset o: object {:nowarn} | true)

    // Equals(System.Guid).
    function m_48dc2240a8873213(g: x_82e661ec87fd7377): bool
    {
        this == g
    }

    // op_Equality(System.Guid,System.Guid).
    static function m_a7989e47847b0d4c(a: x_82e661ec87fd7377, b: x_82e661ec87fd7377): bool
    {
        a == b
    }

    // op_Inequality(System.Guid,System.Guid).
    static function m_203e90a7e5248fbf(a: x_82e661ec87fd7377, b: x_82e661ec87fd7377): bool
    {
        a != b
    }
}
