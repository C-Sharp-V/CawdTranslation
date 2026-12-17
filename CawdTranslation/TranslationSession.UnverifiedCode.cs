namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;

/// <content>
/// Recognizes the types and members excluded from the verification with the <c>&lt;unverified&gt;</c> tag, which are handled as generated code, and reports
/// them (see the Unverified Code section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // An unverified member of a type that is not unverified must be a method or a property, of a type without invariants.
    private void CheckUnverifiedMember(INamedTypeSymbol type, ISymbol member)
    {
        string? Kind = member switch
        {
            IFieldSymbol => "field",
            IEventSymbol => "event",
            IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "constructor",
            IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "operator",
            _ => null,
        };

        if (Kind is not null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified {Kind} {member.ToDisplayString()} of {type.ToDisplayString()} is not supported in a verified type.", DeclarationRules.GetLocation(member), member);

        if (Invariants.HasInvariants(type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified member {member.ToDisplayString()} of {type.ToDisplayString()} is not supported, since the type has invariants.", DeclarationRules.GetLocation(member), member);
    }
}
