namespace CSharpV.Cawd.Translation;

using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an unsupported feature encountered during a translation.
/// </summary>
[DebuggerDisplay("{Message,nq}")]
public class Unsupported
{
    /// <summary>
    /// The name of the variable that holds the return value in the synthetic method of a condition. Its second letter is the Cyrillic letter е, so that it is not a name of the code.
    /// </summary>
    internal const string ReturnValueVariableName = "rеsult";

    #region Init
    /// <summary>
    /// Gets the empty instance: <see cref="UnsupportedCode.None"/>, <see cref="string.Empty"/> and <see cref="Location.None"/>.
    /// </summary>
    public static Unsupported Empty { get; } = new();

    /// <summary>
    /// Creates an unsupported feature, whose message begins with the identifier of its code.
    /// </summary>
    /// <param name="code">The code of the feature.</param>
    /// <param name="detail">The detail of what is not supported.</param>
    /// <param name="location">The location of the feature in the C# code.</param>
    /// <returns>The unsupported feature, with a message such as <c>CAWD4002: goto case is not supported.</c>.</returns>
    /// <remarks>
    /// The name of the variable that holds the return value of a condition is replaced by the keyword of the code.
    /// </remarks>
    internal static Unsupported Create(UnsupportedCode code, string detail, Location location)
        => new() { Code = code, Message = $"{GetIdentifier(code)}: {detail.Replace(ReturnValueVariableName, "result", StringComparison.Ordinal)}", Location = location };
    #endregion

    #region Properties
    /// <summary>
    /// Gets the code of the unsupported feature. The default is <see cref="UnsupportedCode.None"/>.
    /// </summary>
    public UnsupportedCode Code { get; init; }

    /// <summary>
    /// Gets the message, which begins with the identifier of the code, followed by <c>: </c> and the detail of what is not supported. The default is <see cref="string.Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Message { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the location of the unsupported feature in the C# code. The default is <see cref="Location.None"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Location Location { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = Location.None;
    #endregion

    /// <summary>
    /// Gets the identifier of a code: <c>CAWD</c> followed by its value in four decimal digits.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The identifier, such as <c>CAWD4002</c>.</returns>
    internal static string GetIdentifier(UnsupportedCode code)
        => $"CAWD{((int)code).ToString("D4", CultureInfo.InvariantCulture)}";
}
