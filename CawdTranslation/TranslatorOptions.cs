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

    /// <summary>
    /// Gets the callback that the translation calls from time to time, to signal that it is still running. The default is <see langword="null"/>, for no signal.
    /// </summary>
    /// <remarks>
    /// <para>The callback is called on the thread that translates, at the start of the translation, at the start of the translation of each type, before each member of a type, and at the end of the translation.</para>
    /// <para>Its argument is an estimate of the progress of the translation, as a percentage from 0 to 100. The total amount of work is not known in advance, since the dependencies of the translated symbols are discovered during the translation: the estimate is based on the size of the source of the types known so far. It never decreases, and is 100 only in the last call. Several calls can have the same value.</para>
    /// <para>The callback must return quickly and must not throw: an exception it throws ends the translation and is passed to the caller of <see cref="Translator.Translate(Microsoft.CodeAnalysis.Compilation, ReadOnlySpan{Microsoft.CodeAnalysis.ISymbol})"/>.</para>
    /// </remarks>
    public Action<int>? Heartbeat { get; init; }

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
