// System.Version: an immutable object whose components are const fields, so that its getters and comparison operators are framework functions that read
// no mutable state. An undefined Build or Revision component is -1, as in .NET.
trait t_44eee26b1a2f22fb extends object
{
    const MajorComponent: int32
    const MinorComponent: int32
    const BuildComponent: int32
    const RevisionComponent: int32

    // get_Major.
    function m_63ab7aa0a9e41b33(): int32
    {
        MajorComponent
    }

    // get_Minor.
    function m_20902dda14377004(): int32
    {
        MinorComponent
    }

    // get_Build.
    function m_adae2ff2ccec9987(): int32
    {
        BuildComponent
    }

    // get_Revision.
    function m_bff562b5a8746390(): int32
    {
        RevisionComponent
    }

    // op_Equality(System.Version,System.Version).
    static function m_1d04dca88c492166(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        if v1 == null || v2 == null then v1 == v2 else CompareVersions(v1, v2) == 0
    }

    // op_Inequality(System.Version,System.Version).
    static function m_b53c198bb9dd92d9(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        !m_1d04dca88c492166(v1, v2)
    }

    // op_LessThan(System.Version,System.Version): null is less than any version.
    static function m_ce9bb0b6ebdfc205(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        if v1 == null then v2 != null else v2 != null && CompareVersions(v1, v2) < 0
    }

    // op_LessThanOrEqual(System.Version,System.Version).
    static function m_c81359dc5a2ee1c7(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        if v1 == null then true else v2 != null && CompareVersions(v1, v2) <= 0
    }

    // op_GreaterThan(System.Version,System.Version).
    static function m_8651f2595cfd13b1(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        m_ce9bb0b6ebdfc205(v2, v1)
    }

    // op_GreaterThanOrEqual(System.Version,System.Version).
    static function m_f988cb869e11ae70(v1: t_44eee26b1a2f22fb?, v2: t_44eee26b1a2f22fb?): bool
    {
        m_c81359dc5a2ee1c7(v2, v1)
    }
}

// The comparison of two versions, component by component, as Version.CompareTo: negative, zero or positive.
function CompareVersions(v1: t_44eee26b1a2f22fb, v2: t_44eee26b1a2f22fb): int
{
    if v1.MajorComponent != v2.MajorComponent then v1.MajorComponent as int - v2.MajorComponent as int
    else if v1.MinorComponent != v2.MinorComponent then v1.MinorComponent as int - v2.MinorComponent as int
    else if v1.BuildComponent != v2.BuildComponent then v1.BuildComponent as int - v2.BuildComponent as int
    else v1.RevisionComponent as int - v2.RevisionComponent as int
}

// The constructors of System.Version. ArgumentOutOfRangeException, thrown for a negative component, is a precondition.
class c_44eee26b1a2f22fb extends t_44eee26b1a2f22fb
{
    // #ctor: version 0.0.
    constructor n_981792882e70e2f8()
        ensures MajorComponent == 0 && MinorComponent == 0 && BuildComponent == -1 && RevisionComponent == -1
    {
        MajorComponent := 0;
        MinorComponent := 0;
        BuildComponent := -1;
        RevisionComponent := -1;
    }

    // #ctor(System.Int32,System.Int32).
    constructor n_6aa2ed9d6ab733b9(major: int32, minor: int32)
        requires 0 <= major && 0 <= minor
        ensures MajorComponent == major && MinorComponent == minor && BuildComponent == -1 && RevisionComponent == -1
    {
        MajorComponent := major;
        MinorComponent := minor;
        BuildComponent := -1;
        RevisionComponent := -1;
    }

    // #ctor(System.Int32,System.Int32,System.Int32).
    constructor n_14bd332f8d1b4e5f(major: int32, minor: int32, build: int32)
        requires 0 <= major && 0 <= minor && 0 <= build
        ensures MajorComponent == major && MinorComponent == minor && BuildComponent == build && RevisionComponent == -1
    {
        MajorComponent := major;
        MinorComponent := minor;
        BuildComponent := build;
        RevisionComponent := -1;
    }

    // #ctor(System.Int32,System.Int32,System.Int32,System.Int32).
    constructor n_1ffe0791edf20095(major: int32, minor: int32, build: int32, revision: int32)
        requires 0 <= major && 0 <= minor && 0 <= build && 0 <= revision
        ensures MajorComponent == major && MinorComponent == minor && BuildComponent == build && RevisionComponent == revision
    {
        MajorComponent := major;
        MinorComponent := minor;
        BuildComponent := build;
        RevisionComponent := revision;
    }
}
