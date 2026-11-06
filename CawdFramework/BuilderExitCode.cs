namespace CSharpV.Cawd.Framework;

/// <summary>
/// The exit codes of the framework builder (see the Messages section of the specification).
/// </summary>
internal enum BuilderExitCode
{
    /// <summary>
    /// The framework is built, with or without warnings.
    /// </summary>
    Success = 0,

    /// <summary>
    /// An error in the command line or in the manifest source.
    /// </summary>
    InvalidInput = 1,

    /// <summary>
    /// An error of the environment: reference assemblies not found, Dafny that cannot be run or has the wrong version, files that cannot be copied.
    /// </summary>
    EnvironmentError = 2,

    /// <summary>
    /// Dafny reported errors when building the library.
    /// </summary>
    DafnyError = 3,
}
