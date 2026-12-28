namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// The postconditions of a constructor that remain true for the object that a static readonly field contains (see the Known Static Values section of the specification).
/// </summary>
/// <param name="Creation">The creation of the object.</param>
/// <param name="Preconditions">The preconditions of the constructor. The postconditions are true only if they are.</param>
/// <param name="Postconditions">The postconditions.</param>
internal record CreationFacts(IObjectCreationOperation Creation, ImmutableArray<BoundCondition> Preconditions, ImmutableArray<BoundCondition> Postconditions);
