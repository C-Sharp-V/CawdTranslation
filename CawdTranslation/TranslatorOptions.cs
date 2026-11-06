namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;

/// <summary>
/// Represents the options of a translation.
/// </summary>
[DebuggerDisplay("{DafnyVersion,nq}")]
public class TranslatorOptions
{
    /// <summary>
    /// The only version of Dafny that the translation supports.
    /// </summary>
    public const string SupportedDafnyVersion = "4.11.0";

    /// <summary>
    /// Gets the version of Dafny to translate to. The default is <c>4.11.0</c>, the only supported version.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The value is not <c>4.11.0</c>.</exception>
    public string DafnyVersion { get; init => field = ValidateDafnyVersion(value); } = SupportedDafnyVersion;

    /// <summary>
    /// Gets the size of the <see langword="nint"/> and <see langword="nuint"/> types. The default is <see cref="NativeIntegerSize.Bits64"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined in <see cref="Translation.NativeIntegerSize"/>.</exception>
    public NativeIntegerSize NativeIntegerSize { get; init => field = ValidateNativeIntegerSize(value); } = NativeIntegerSize.Bits64;

    private static string ValidateDafnyVersion(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value == SupportedDafnyVersion
            ? value
            : throw new NotSupportedException($"Dafny version {value} is not supported: the translation library only supports version {SupportedDafnyVersion}.");
    }

    private static NativeIntegerSize ValidateNativeIntegerSize(NativeIntegerSize value)
        => value is NativeIntegerSize.Bits32 or NativeIntegerSize.Bits64
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The value is not a native integer size.");
}
