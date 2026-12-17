namespace CSharpV.Cawd.Translation;

/// <summary>
/// The state of the translation of the body being written, shared by the code that writes it and the code that analyzes it.
/// </summary>
internal sealed class TranslationState
{
    /// <summary>
    /// Gets or sets the context of the body being written, or <see langword="null"/> outside a body.
    /// </summary>
    public BodyContext? CurrentBody { get; set; }

    /// <summary>
    /// Gets or sets the number of nested Dafny lambdas being written, out of which nothing can be hoisted.
    /// </summary>
    public int PureLambdaDepth { get; set; }

    /// <summary>
    /// Gets a value indicating whether statements can be written before the expression being written: it is in a body, outside a Dafny lambda.
    /// </summary>
    public bool IsHoistingPossible
        => CurrentBody is not null && PureLambdaDepth == 0;
}
