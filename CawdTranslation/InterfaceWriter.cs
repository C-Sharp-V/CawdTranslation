namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates interfaces to traits (see the Interface section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="fileList">The Dafny files of the translation.</param>
/// <param name="baseTypes">Translates the base lists of types, and checks their bases.</param>
/// <param name="typeMembers">Checks and translates the members of types, in the order of their declaration.</param>
internal sealed class InterfaceWriter(DafnyNames names, InvariantConditions invariants, ErrorRecovery recovery, TypeParameterWriter typeParameters, List<DafnyFile> fileList, BaseWriter baseTypes, TypeMemberWriter typeMembers)
{
    /// <summary>
    /// Translates an interface.
    /// </summary>
    /// <param name="type">The interface.</param>
    /// <exception cref="UnsupportedException">The interface is not supported.</exception>
    public void TranslateInterface(INamedTypeSymbol type)
    {
        List<InterfaceDeclarationSyntax> Parts = DeclarationRules.GetDeclarations<InterfaceDeclarationSyntax>(type);
        Location TypeLocation = Parts[0].Identifier.GetLocation();
        Counterpart NameCounterpart = Counterpart.Of(Parts[0].Identifier);

        foreach (InterfaceDeclarationSyntax Part in Parts)
            SupportRules.CheckModifiers(Part.Modifiers, [], type);

        // An interface has no invariants: a tag is reported.
        _ = invariants.GetOwnInvariants(type);

        SupportRules.CheckAttributes(type, AttributeTarget.Other);
        baseTypes.CheckBases(type, TypeLocation);
        CheckInterfaceMembers(type);

        DafnyWriter Writer = new();
        string Name = names.GetTypeName(type, IdentifierKind.Interface, TypeLocation);

        Writer.Write("trait", NameCounterpart);
        Writer.WriteSpace();
        Writer.Write(Name, NameCounterpart);
        typeParameters.WriteTypeParameters(Writer, type, NameCounterpart);
        baseTypes.WriteExtends(Writer, type, [.. Parts], NameCounterpart);
        Writer.WriteLine();
        Writer.Write("{", NameCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        bool IsFirst = true;

        typeMembers.WriteMembers(Writer, type, Parts, ref IsFirst);

        Writer.Unindent();
        Writer.Write("}", NameCounterpart);
        Writer.WriteLine();

        fileList.Add(Writer.ToFile($"{Name}.dfy"));
    }

    // A member that is not supported is skipped when the members are written.
    private void CheckInterfaceMembers(INamedTypeSymbol type)
    {
        foreach (ISymbol Member in type.GetMembers())
            _ = recovery.RecoverSymbol(Member, () => CheckInterfaceMember(type, Member));
    }

    private static void CheckInterfaceMember(INamedTypeSymbol type, ISymbol member)
    {
        if (member.IsStatic)
            throw UnsupportedException.Create(UnsupportedCode.InterfaceStaticMember, $"The static member {member.Name} of the interface {type.ToDisplayString()} is not supported.", DeclarationRules.GetLocation(member));

        if (member is not (IMethodSymbol or IPropertySymbol))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedMemberKind, $"The member {member.Name} of the interface {type.ToDisplayString()} is not a method or a property.", DeclarationRules.GetLocation(member));

        if (!member.IsAbstract)
            throw UnsupportedException.Create(UnsupportedCode.InterfaceMemberWithBody, $"The member {member.Name} of the interface {type.ToDisplayString()} has a body.", DeclarationRules.GetLocation(member));
    }
}
