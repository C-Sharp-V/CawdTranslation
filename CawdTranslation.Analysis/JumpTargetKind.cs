namespace CSharpV.Cawd.Translation.Analysis;

/// <summary>
/// Specifies the kind of statement that a <see langword="break"/> or <see langword="continue"/> statement can apply to.
/// </summary>
internal enum JumpTargetKind
{
    /// <summary>
    /// A <see langword="while"/> loop, or the second copy of the body of a <see langword="do"/> statement.
    /// </summary>
    Loop,

    /// <summary>
    /// A <see langword="for"/> loop, where <see langword="continue"/> is not supported.
    /// </summary>
    ForLoop,

    /// <summary>
    /// The first copy of the body of a <see langword="do"/> statement, left with <c>break dw_k;</c> and <c>break dc_k;</c>.
    /// </summary>
    FirstIteration,

    /// <summary>
    /// A <see langword="switch"/> statement, left with <c>break sw_k;</c>.
    /// </summary>
    Switch,
}
