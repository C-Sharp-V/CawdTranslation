namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Translates the nullable analysis attributes of a member, of its parameters and of its return value to <c>requires</c> and <c>ensures</c> clauses (see the
/// Nullable Analysis Attributes section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string NullableAttributeNamespace = "System.Diagnostics.CodeAnalysis";
    private const string NotNullAttributeName = "NotNullAttribute";
    private const string NotNullWhenAttributeName = "NotNullWhenAttribute";
    private const string NotNullIfNotNullAttributeName = "NotNullIfNotNullAttribute";
    private const string DisallowNullAttributeName = "DisallowNullAttribute";
    private const string MemberNotNullAttributeName = "MemberNotNullAttribute";
    private const string MemberNotNullWhenAttributeName = "MemberNotNullWhenAttribute";
    private const string DoesNotReturnAttributeName = "DoesNotReturnAttribute";
    private const string DoesNotReturnIfAttributeName = "DoesNotReturnIfAttribute";
    private const string NotNullText = " != null";
    private const string ImpliesText = " ==> ";

    /// <summary>
    /// Writes a <c>requires</c> clause for each <c>[DisallowNull]</c> attribute of a parameter of a member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member.</param>
    private void WriteAttributeRequiresClauses(DafnyWriter writer, IMethodSymbol member)
    {
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);

        foreach (IParameterSymbol Parameter in member.Parameters.Where(p => p.RefKind != RefKind.Out && CanHoldNull(p.Type)))
        {
            if (FindNullableAttribute(Parameter.GetAttributes(), DisallowNullAttributeName) is not AttributeData Attribute)
                continue;

            string Name = GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition: false, isThrowing: false);

            WriteAttributeClause(writer, RequiresKeyword, GetAttributeCounterpart(Attribute), isGuarded: false, (p, c) => WriteNotNull(p, Name, Parameter.Type, c));
        }
    }

    /// <summary>
    /// Writes an <c>ensures</c> clause for each nullable analysis attribute of a member, of its parameters and of its return value that states a condition on
    /// a normal return.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <exception cref="UnsupportedException">A member named by <c>MemberNotNull</c> or <c>MemberNotNullWhen</c> is not a field nor a property whose
    /// <c>get</c> accessor is a pure getter.</exception>
    private void WriteAttributeEnsuresClauses(DafnyWriter writer, IMethodSymbol member, bool isThrowing)
    {
        foreach ((Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write) in GetAttributeEnsuresClauses(member, isThrowing))
            WriteAttributeClause(writer, EnsuresKeyword, Counterpart, isThrowing, Write);
    }

    // Whether the attributes of a member give it ensures clauses, which name the result of a function.
    private bool HasAttributeEnsuresClauses(IMethodSymbol member)
        => GetAttributeEnsuresClauses(member, isThrowing: false).Count > 0;

    private List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> GetAttributeEnsuresClauses(IMethodSymbol member, bool isThrowing)
    {
        List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> ClauseList = [];
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);
        string ReturnValue = GetReturnValueName(member, isThrowing);
        bool ReturnsBool = member.ReturnType.SpecialType == SpecialType.System_Boolean;

        foreach (IParameterSymbol Parameter in member.Parameters)
        {
            ImmutableArray<AttributeData> Attributes = Parameter.GetAttributes();
            string Name = GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition: true, isThrowing);
            bool IsNullable = CanHoldNull(Parameter.Type);

            if (IsNullable && FindNullableAttribute(Attributes, NotNullAttributeName) is AttributeData NotNull)
                ClauseList.Add((GetAttributeCounterpart(NotNull), (p, c) => WriteNotNull(p, Name, Parameter.Type, c)));

            if (IsNullable && ReturnsBool && FindNullableAttribute(Attributes, NotNullWhenAttributeName) is AttributeData NotNullWhen && GetBoolArgument(NotNullWhen) is string When)
                ClauseList.Add((GetAttributeCounterpart(NotNullWhen), (p, c) => WriteWhen(p, ReturnValue, When, c, q => WriteNotNull(q, Name, Parameter.Type, c))));

            if (IsNullable && DeclarationRules.IsReferenceParameter(Parameter) && FindNullableAttribute(Attributes, NotNullIfNotNullAttributeName) is AttributeData IfNotNull &&
                FindNamedParameter(member, IfNotNull) is IParameterSymbol Source)
            {
                string SourceName = GetConditionParameterName(Source, ReferenceParameterList, isPostcondition: false, isThrowing: false);

                ClauseList.Add((GetAttributeCounterpart(IfNotNull), (p, c) => WriteIfNotNull(p, Source, SourceName, c, q => WriteNotNull(q, Name, Parameter.Type, c))));
            }

            if (Parameter.Type.SpecialType == SpecialType.System_Boolean && FindNullableAttribute(Attributes, DoesNotReturnIfAttributeName) is AttributeData DoesNotReturnIf &&
                GetBoolArgument(DoesNotReturnIf) is string Value)
            {
                ClauseList.Add((GetAttributeCounterpart(DoesNotReturnIf), (p, c) => p.WriteText(Value == "true" ? $"!{Name}" : Name, c)));
            }
        }

        AddReturnClauses(ClauseList, member, ReturnValue);
        AddMemberClauses(ClauseList, member, ReturnValue, ReturnsBool);
        return ClauseList;
    }

    private void AddReturnClauses(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IMethodSymbol member, string returnValue)
    {
        if (member.ReturnsVoid || TypeRules.IsTaskType(member.ReturnType) || !CanHoldNull(member.ReturnType))
            return;

        ImmutableArray<AttributeData> Attributes = member.GetReturnTypeAttributes();
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);

        if (FindNullableAttribute(Attributes, NotNullAttributeName) is AttributeData NotNull)
            clauseList.Add((GetAttributeCounterpart(NotNull), (p, c) => WriteNotNull(p, returnValue, member.ReturnType, c)));

        if (FindNullableAttribute(Attributes, NotNullIfNotNullAttributeName) is AttributeData IfNotNull && FindNamedParameter(member, IfNotNull) is IParameterSymbol Source)
        {
            string SourceName = GetConditionParameterName(Source, ReferenceParameterList, isPostcondition: false, isThrowing: false);

            clauseList.Add((GetAttributeCounterpart(IfNotNull), (p, c) => WriteIfNotNull(p, Source, SourceName, c, q => WriteNotNull(q, returnValue, member.ReturnType, c))));
        }
    }

    private void AddMemberClauses(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IMethodSymbol member, string returnValue, bool returnsBool)
    {
        ImmutableArray<AttributeData> Attributes = member.GetAttributes();

        foreach (AttributeData Attribute in Attributes.Where(p => IsNullableAttribute(p, MemberNotNullAttributeName)))
        {
            List<ISymbol> MemberList = GetNotNullMembers(member, Attribute, Attribute.ConstructorArguments);

            if (MemberList.Count > 0)
                clauseList.Add((GetAttributeCounterpart(Attribute), (p, c) => WriteMembersNotNull(p, MemberList, c)));
        }

        if (returnsBool)
        {
            foreach (AttributeData Attribute in Attributes.Where(p => IsNullableAttribute(p, MemberNotNullWhenAttributeName)))
            {
                List<ISymbol> MemberList = GetNotNullMembers(member, Attribute, Attribute.ConstructorArguments.Skip(1));

                if (MemberList.Count > 0 && GetBoolArgument(Attribute) is string When)
                    clauseList.Add((GetAttributeCounterpart(Attribute), (p, c) => WriteWhen(p, returnValue, When, c, q => WriteMembersNotNull(q, MemberList, c, isGrouped: true))));
            }
        }

        if (FindNullableAttribute(Attributes, DoesNotReturnAttributeName) is AttributeData DoesNotReturn)
            clauseList.Add((GetAttributeCounterpart(DoesNotReturn), (p, c) => p.Write("false", c)));
    }

    private static void WriteAttributeClause(DafnyWriter writer, string keyword, Counterpart counterpart, bool isGuarded, Action<DafnyWriter, Counterpart> write)
    {
        writer.Indent();
        writer.Write(keyword, counterpart);
        writer.WriteSpace();

        if (isGuarded)
            writer.WriteText("result.Normal? ==> (", counterpart);

        write(writer, counterpart);

        if (isGuarded)
            writer.Write(")", counterpart);

        writer.WriteLine();
        writer.Unindent();
    }

    // <<name>> != null, or <<name>>.HasValue? for a nullable value type.
    private static void WriteNotNull(DafnyWriter writer, string name, ITypeSymbol type, Counterpart counterpart)
        => writer.WriteText(TypeRules.IsNullableValueType(type) ? $"{name}.HasValue?" : $"{name}{NotNullText}", counterpart);

    // <<result>> == <<b>> ==> <<condition>>
    private static void WriteWhen(DafnyWriter writer, string returnValue, string when, Counterpart counterpart, Action<DafnyWriter> writeCondition)
    {
        writer.WriteText($"{returnValue} == {when}{ImpliesText}", counterpart);
        writeCondition(writer);
    }

    // <<q>> != null ==> <<condition>>, or only the condition if q cannot be null.
    private static void WriteIfNotNull(DafnyWriter writer, IParameterSymbol source, string sourceName, Counterpart counterpart, Action<DafnyWriter> writeCondition)
    {
        if (CanHoldNull(source.Type))
        {
            WriteNotNull(writer, sourceName, source.Type, counterpart);
            writer.WriteText(ImpliesText, counterpart);
        }

        writeCondition(writer);
    }

    // <<m1>> != null && ... && <<mN>> != null, in parentheses after ==>.
    private void WriteMembersNotNull(DafnyWriter writer, List<ISymbol> memberList, Counterpart counterpart, bool isGrouped = false)
    {
        bool IsParenthesized = isGrouped && memberList.Count > 1;

        if (IsParenthesized)
            writer.Write("(", counterpart);

        for (int i = 0; i < memberList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" && ", counterpart);

            DafnyWriter Access = new();
            WriteNotNullMemberAccess(Access, memberList[i], counterpart);
            writer.Append(Access);

            ITypeSymbol Type = memberList[i] is IFieldSymbol Field ? Field.Type : ((IPropertySymbol)memberList[i]).Type;

            if (TypeRules.IsNullableValueType(Type))
                writer.WriteText(".HasValue?", counterpart);
            else
                writer.WriteText(NotNullText, counterpart);
        }

        if (IsParenthesized)
            writer.Write(")", counterpart);
    }

    // this.<<#field>>, the static field in the static state, this.<<#getter>>(), or <<#type>>.<<#getter>>() for a static property.
    private void WriteNotNullMemberAccess(DafnyWriter writer, ISymbol member, Counterpart counterpart)
    {
        Dependencies.RequireType(member.ContainingType);

        if (member is IFieldSymbol)
        {
            if (member.IsStatic)
            {
                WriteStaticFieldAccess(writer, member, counterpart);
                return;
            }

            writer.WriteText("this.", counterpart);
            writer.Write(Names.GetFieldName(member), counterpart);
            return;
        }

        IMethodSymbol Getter = ((IPropertySymbol)member).GetMethod ?? throw new InvalidOperationException($"The property {member.Name} has no get accessor.");
        Location MemberLocation = DeclarationRules.GetLocation(member);

        if (member.IsStatic)
            Parts.WriteStaticPrefix(writer, member.ContainingType, counterpart, MemberLocation);
        else
            writer.WriteText("this.", counterpart);

        writer.Write(Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(Getter)), Getter.Name, MemberLocation), counterpart);
        writer.WriteText("()", counterpart);
    }

    /// <summary>
    /// Gets the members named by a <c>MemberNotNull</c> or <c>MemberNotNullWhen</c> attribute that can be <see langword="null"/>.
    /// </summary>
    /// <param name="member">The member that has the attribute.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="arguments">The arguments that name the members.</param>
    /// <returns>The fields and the properties.</returns>
    /// <exception cref="UnsupportedException">A member is not a field nor a property whose <c>get</c> accessor is a pure getter.</exception>
    private List<ISymbol> GetNotNullMembers(IMethodSymbol member, AttributeData attribute, IEnumerable<TypedConstant> arguments)
    {
        List<ISymbol> MemberList = [];

        foreach (TypedConstant Argument in arguments)
        {
            IEnumerable<TypedConstant> Names = Argument.Kind == TypedConstantKind.Array ? Argument.Values : [Argument];

            foreach (string Name in Names.Select(p => p.Value).OfType<string>())
            {
                ISymbol Named = FindNotNullMember(member.ContainingType, Name) ?? throw UnsupportedException.Create(UnsupportedCode.UnsupportedNotNullMember, $"The member {Name} named by an attribute of {member.ToDisplayString()} is not a field or a property whose get accessor is a pure getter.", GetAttributeLocation(attribute));
                ITypeSymbol Type = Named is IFieldSymbol Field ? Field.Type : ((IPropertySymbol)Named).Type;

                if (CanHoldNull(Type))
                    MemberList.Add(Named);
            }
        }

        return MemberList;
    }

    // A field, or a property whose get accessor is a pure getter, of the type or of one of its base types.
    private ISymbol? FindNotNullMember(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
        {
            if (Current.GetMembers(name).FirstOrDefault() is ISymbol Member)
                return IsNotNullMember(Member) ? Member : null;
        }

        return null;
    }

    private bool IsNotNullMember(ISymbol member)
        => member is IFieldSymbol || (member is IPropertySymbol { GetMethod: IMethodSymbol Getter } && !member.DeclaringSyntaxReferences.IsEmpty && Analysis.IsPureGetter(Getter.OriginalDefinition));

    // The parameter named by the argument of a NotNullIfNotNull attribute.
    private static IParameterSymbol? FindNamedParameter(IMethodSymbol member, AttributeData attribute)
        => attribute.ConstructorArguments.FirstOrDefault().Value is string Name ? member.Parameters.FirstOrDefault(p => p.Name == Name) : null;

    // The bool argument of an attribute, as a Dafny literal.
    private static string? GetBoolArgument(AttributeData attribute)
        => attribute.ConstructorArguments.FirstOrDefault().Value is bool Value ? (Value ? "true" : "false") : null;

    // A value of the type can be null: a nullable value type, or a reference type annotated as nullable.
    private static bool CanHoldNull(ITypeSymbol type)
        => TypeRules.IsNullableValueType(type) || (type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.Annotated);

    private static AttributeData? FindNullableAttribute(IEnumerable<AttributeData> attributes, string name)
        => attributes.FirstOrDefault(p => IsNullableAttribute(p, name));

    private static bool IsNullableAttribute(AttributeData attribute, string name)
        => attribute.AttributeClass is INamedTypeSymbol Class && Class.Name == name && Class.ContainingNamespace.ToDisplayString() == NullableAttributeNamespace;

    private static Counterpart GetAttributeCounterpart(AttributeData attribute)
        => attribute.ApplicationSyntaxReference?.GetSyntax() is SyntaxNode Syntax ? Counterpart.Of(Syntax) : Counterpart.Approximate;

    private static Location GetAttributeLocation(AttributeData attribute)
        => attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? Location.None;
}
