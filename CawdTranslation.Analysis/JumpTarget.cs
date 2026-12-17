namespace CSharpV.Cawd.Translation.Analysis;

/// <summary>
/// Represents a statement that a <see langword="break"/> or <see langword="continue"/> statement can apply to.
/// </summary>
/// <param name="Kind">The kind of statement.</param>
/// <param name="Number">The number of the <see langword="do"/> or <see langword="switch"/> statement in the method, or 0 for a loop.</param>
/// <param name="HasHoistedCondition">Whether the condition of the loop contains hoisted expressions, which a <see langword="continue"/> statement would skip.</param>
internal sealed record JumpTarget(JumpTargetKind Kind, int Number, bool HasHoistedCondition);
