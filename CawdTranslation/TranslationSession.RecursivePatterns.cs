namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates property patterns and positional patterns, whose sub-patterns are tested against the members of the value (see the Patterns section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The condition of the type of the pattern, or <<value>> != null, followed by && and the condition of each sub-pattern.
    private void WriteRecursiveCondition(DafnyWriter writer, IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart)
    {
        Location PatternLocation = pattern.Syntax.GetLocation();
        DafnyWriter Converted = GetRecursiveConverted(pattern, value, inputType, counterpart, out ITypeSymbol ConvertedType, out bool HasTypeTest);
        List<Action<DafnyWriter>> PartList = [];

        if (HasTypeTest)
        {
            PartList.Add(p => WriteTypeCondition(p, inputType, pattern.MatchedType ?? inputType, value, counterpart, PatternLocation));
        }
        else if (TypeRules.IsNullableValueType(inputType))
        {
            PartList.Add(p =>
            {
                p.Append(value);
                p.WriteText(".HasValue?", counterpart);
            });
        }
        else if (TypeRules.CanBeNull(inputType))
        {
            PartList.Add(p =>
            {
                p.Append(value);
                p.WriteText(" != null", counterpart);
            });
        }

        foreach ((IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type) in GetSubpatternValues(pattern, Converted, ConvertedType, counterpart))
            PartList.Add(p => WritePatternCondition(p, Pattern, Value, Type, counterpart));

        if (PartList.Count == 0)
        {
            writer.Write("true", counterpart);
            return;
        }

        writer.Write("(", counterpart);

        for (int i = 0; i < PartList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" && ", counterpart);

            PartList[i](writer);
        }

        writer.Write(")", counterpart);
    }

    // The bindings of the sub-patterns, and <<#name>> := <<converted>>; if the pattern declares a variable.
    private void WriteRecursiveBindings(DafnyWriter main, IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType)
    {
        Counterpart PatternCounterpart = Counterpart.Of(pattern.Syntax);
        DafnyWriter Converted = GetRecursiveConverted(pattern, value, inputType, PatternCounterpart, out ITypeSymbol ConvertedType, out _);

        foreach ((IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type) in GetSubpatternValues(pattern, Converted, ConvertedType, PatternCounterpart))
            WritePatternBindings(main, Pattern, Value, Type);

        if (pattern.DeclaredSymbol is not ILocalSymbol Local)
            return;

        main.Write(Names.GetLocalName(Local), PatternCounterpart);
        main.WriteText(" := ", PatternCounterpart);
        main.Append(Converted);
        main.Write(";", PatternCounterpart);
        main.WriteLine();
    }

    // The value converted to the type of the pattern: (<<value>> as <<type>>) for a derived type, <<value>>.Value for a nullable value type, and the value itself otherwise.
    private DafnyWriter GetRecursiveConverted(IRecursivePatternOperation pattern, DafnyWriter value, ITypeSymbol inputType, Counterpart counterpart, out ITypeSymbol convertedType, out bool hasTypeTest)
    {
        ITypeSymbol Matched = pattern.MatchedType ?? inputType;
        DafnyWriter Converted = new();

        hasTypeTest = !Matched.Equals(inputType, SymbolEqualityComparer.Default) && !TypeRules.IsNullableOf(inputType, Matched);
        convertedType = Matched;
        Converted.Append(value);

        if (TypeRules.IsNullableValueType(inputType))
        {
            Converted.WriteText(".Value", counterpart);
            convertedType = TypeRules.GetNullableUnderlyingType(inputType);
        }
        else if (hasTypeTest && Matched is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Named && !TypeRules.IsSameOrBase(Named, inputType))
        {
            DafnyWriter Narrowed = new();

            Narrowed.Write("(", counterpart);
            Conversions.WriteConvertedValue(Narrowed, value, Named, counterpart, pattern.Syntax.GetLocation());
            Narrowed.Write(")", counterpart);
            return Narrowed;
        }

        return Converted;
    }

    // The sub-patterns, with the value of their member or element, and its type.
    private List<(IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type)> GetSubpatternValues(IRecursivePatternOperation pattern, DafnyWriter converted, ITypeSymbol convertedType, Counterpart counterpart)
    {
        List<(IPatternOperation Pattern, DafnyWriter Value, ITypeSymbol Type)> SubpatternList = [];

        foreach (IPropertySubpatternOperation Subpattern in pattern.PropertySubpatterns)
            SubpatternList.Add((Subpattern.Pattern, GetMemberValue(Subpattern.Member, converted, counterpart), GetMemberType(Subpattern.Member)));

        if (!pattern.DeconstructionSubpatterns.IsEmpty)
        {
            List<(DafnyWriter Element, ITypeSymbol Type)> ElementList = GetDeconstructedElements(converted, convertedType, pattern);

            for (int i = 0; i < pattern.DeconstructionSubpatterns.Length; i++)
                SubpatternList.Add((pattern.DeconstructionSubpatterns[i], ElementList[i].Element, ElementList[i].Type));
        }

        return SubpatternList;
    }

    private static ITypeSymbol GetMemberType(IOperation member)
        => member switch
        {
            IFieldReferenceOperation Field => Field.Field.Type,
            IPropertyReferenceOperation Property => Property.Property.Type,
            _ => member.Type ?? throw new InvalidOperationException($"The member {member.Syntax} has no type."),
        };

    // The value of a member of a pattern, or of a chain of members such as Name.Length: a field, the element of a tuple, or a property whose get accessor is a
    // pure getter or a framework function.
    private DafnyWriter GetMemberValue(IOperation member, DafnyWriter converted, Counterpart counterpart)
    {
        Counterpart MemberCounterpart = Counterpart.Of(member.Syntax);
        DafnyWriter Value = new();
        IOperation? Instance = member is IMemberReferenceOperation Reference ? Reference.Instance : null;
        DafnyWriter Inner = Instance is null or IInstanceReferenceOperation ? converted : GetMemberValue(Instance, converted, counterpart);

        switch (member)
        {
            case IFieldReferenceOperation Field when MemberRules.IsTupleElement(Field.Field):
                Value.Append(Inner);
                Value.WriteText($".{MemberRules.GetTupleIndex(Field.Field).ToString(CultureInfo.InvariantCulture)}", MemberCounterpart);
                break;
            case IFieldReferenceOperation { Field.IsStatic: false } Field:
                Value.Append(Inner);
                Value.Write(".", MemberCounterpart);
                Value.Write(Names.GetFieldName(Field.Field.OriginalDefinition), MemberCounterpart);
                break;
            case IPropertyReferenceOperation Property when MemberRules.IsArrayMember(Property.Property) && Property.Property.Name == MemberRules.LengthName:
                Value.WriteText("ArrayLength(", MemberCounterpart);
                Value.Append(Inner);
                Value.Write(")", MemberCounterpart);
                break;
            case IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter, Property.IsStatic: false } when Members.IsFrameworkFunction(Getter) || Analysis.IsPureGetterRead(Getter):
                Value.Append(Inner);
                Value.Write(".", MemberCounterpart);
                Value.Write(Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(Getter.OriginalDefinition)), Getter.Name, member.Syntax.GetLocation()), MemberCounterpart);
                Value.WriteText("()", MemberCounterpart);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedPattern, $"The member {member.Syntax} of a pattern is not a field or a property whose get accessor is a pure getter or a framework function.", member.Syntax.GetLocation());
        }

        return Value;
    }
}
