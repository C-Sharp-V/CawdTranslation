namespace CSharpV.Cawd.Framework;

using System;

/// <summary>
/// Represents an error of the framework builder, which ends the build with an error message and an exit code.
/// </summary>
internal sealed class BuilderException : Exception
{
    #region Init
    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderException"/> class.
    /// </summary>
    public BuilderException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderException"/> class.
    /// </summary>
    /// <param name="message">The error message.</param>
    public BuilderException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderException"/> class.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused the error.</param>
    public BuilderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderException"/> class.
    /// </summary>
    /// <param name="exitCode">The exit code of the builder.</param>
    /// <param name="message">The error message.</param>
    public BuilderException(BuilderExitCode exitCode, string message)
        : base(message)
    {
        ExitCode = exitCode;
    }
    #endregion

    #region Properties
    /// <summary>
    /// Gets the exit code of the builder. The default is <see cref="BuilderExitCode.InvalidInput"/>.
    /// </summary>
    public BuilderExitCode ExitCode { get; } = BuilderExitCode.InvalidInput;
    #endregion
}
