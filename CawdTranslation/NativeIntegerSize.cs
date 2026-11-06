namespace CSharpV.Cawd.Translation;

/// <summary>
/// Specifies the size of the <see langword="nint"/> and <see langword="nuint"/> types in the translated code.
/// </summary>
public enum NativeIntegerSize
{
    /// <summary>
    /// <see langword="nint"/> and <see langword="nuint"/> have 32 bits, as <see langword="int"/> and <see langword="uint"/>.
    /// </summary>
    Bits32 = 0,

    /// <summary>
    /// <see langword="nint"/> and <see langword="nuint"/> have 64 bits, as <see langword="long"/> and <see langword="ulong"/>.
    /// </summary>
    Bits64 = 1,
}
