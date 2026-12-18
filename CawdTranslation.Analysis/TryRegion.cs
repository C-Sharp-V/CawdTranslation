namespace CSharpV.Cawd.Translation.Analysis;

/// <summary>
/// Represents the <see langword="try"/> block or the <see langword="catch"/> blocks of a <see langword="try"/> statement, which change the translation of exception exits and <see langword="return"/> statements.
/// </summary>
/// <param name="Number">The number <c>k</c> of the <see langword="try"/> statement in the method.</param>
/// <param name="IsCatch">Whether the region is the <see langword="catch"/> blocks, left with <c>break d_k;</c>, rather than the <see langword="try"/> block, left with <c>break l_k;</c>.</param>
/// <param name="HasFinally">Whether the <see langword="try"/> statement has a <see langword="finally"/> block.</param>
/// <param name="JumpDepth">The number of statements that <see langword="break"/> and <see langword="continue"/> can apply to, outside the <see langword="try"/> statement.</param>
internal sealed record TryRegion(int Number, bool IsCatch, bool HasFinally, int JumpDepth);
