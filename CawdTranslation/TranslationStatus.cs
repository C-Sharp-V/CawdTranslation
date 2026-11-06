namespace CSharpV.Cawd.Translation;

/// <summary>
/// Specifies the status of a translation.
/// </summary>
public enum TranslationStatus
{
    /// <summary>
    /// The translation was successful.
    /// </summary>
    Success = 0,

    /// <summary>
    /// An unsupported feature was encountered during the translation.
    /// </summary>
    Unsupported = 1,
}
