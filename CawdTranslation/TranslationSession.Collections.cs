namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the collection expressions of classes with an <c>Add</c> method and of framework collections that are readonly structures, and the LINQ
/// materializations to these types (see the Object and Collection Initializers, Spread Elements and LINQ sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string FromElementsName = "FromElements";
    private const string AddName = "Add";

    /// <summary>
    /// Writes a collection of a class or of a framework readonly structure, built from its parts: elements, and spread sources.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The collection expression or the materialization.</param>
    /// <param name="type">The type of the collection.</param>
    /// <param name="partList">The parts, each an element or the source of a spread element, with its counterpart.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The type is not supported, or a source is not an array, a framework collection or a LINQ chain.</exception>
    private void WriteCollection(DafnyWriter writer, IOperation creation, ITypeSymbol? type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Struct } Structure && IsFrameworkCollection(Structure))
        {
            WriteStructureCollection(writer, creation, Structure, partList, counterpart);
            return;
        }

        if (type is INamedTypeSymbol { TypeKind: TypeKind.Class } Class)
        {
            WriteClassCollection(writer, creation, Class, partList, counterpart);
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection {creation.Syntax} is not of an array type, a class with an Add method, or a framework collection that is a readonly structure.", creation.Syntax.GetLocation());
    }

    // The parts of a collection expression. A spread element whose elements need a conversion other than an identity or a reference conversion is not supported.
    private List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> GetCollectionParts(ICollectionExpressionOperation collection)
    {
        List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> PartList = [];

        foreach (IOperation Element in collection.Elements)
        {
            if (Element is not ISpreadOperation Spread)
            {
                PartList.Add((Element, false, Counterpart.Of(Element.Syntax)));
                continue;
            }

            CheckSpreadConversion(Spread, collection.Type is ITypeSymbol CollectionType ? GetEnumerableElementType(CollectionType) : null);
            PartList.Add((Spread.Operand, true, Spread.Syntax is SpreadElementSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(Spread.Syntax)));
        }

        return PartList;
    }

    // The elements of a spread element are added to the collection as they are: their conversion to the element type of the collection must be an identity, or a
    // reference conversion to a base that their type follows.
    private void CheckSpreadConversion(ISpreadOperation spread, ITypeSymbol? collectionElementType)
    {
        Location SpreadLocation = spread.Syntax.GetLocation();

        if (!spread.ElementConversion.IsIdentity && !spread.ElementConversion.IsReference)
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The elements of the spread element {spread.Syntax} are converted to the element type of the collection.", SpreadLocation);

        if (spread.ElementConversion.IsReference && spread.ElementType is ITypeSymbol SpreadType && collectionElementType is not null)
            CheckFollowedBase(collectionElementType, SpreadType, $"The spread element {spread.Syntax}", SpreadLocation);
    }

    // <<#structure>><<typeArguments>>.FromElements(<<part1>> + ... + <<partN>>), or FromElements([]) for an empty collection. A structure is a value, so this
    // is not a creation, and it is translated in place.
    private void WriteStructureCollection(DafnyWriter writer, IOperation creation, INamedTypeSymbol type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        Location CreationLocation = creation.Syntax.GetLocation();

        WriteStaticPrefix(writer, type, counterpart, CreationLocation);
        writer.WriteText($"{FromElementsName}(", counterpart);

        if (partList.Count == 0)
            writer.WriteText("[]", counterpart);

        for (int i = 0; i < partList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" + ", counterpart);

            (IOperation Value, bool IsSpread, Counterpart PartCounterpart) = partList[i];

            if (!IsSpread)
            {
                writer.Write("[", counterpart);
                WriteValue(writer, Value);
                writer.Write("]", counterpart);
            }
            else if (!TryWriteSequence(writer, Value, PartCounterpart))
            {
                throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {Value.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", Value.Syntax.GetLocation());
            }
        }

        writer.Write(")", counterpart);
    }

    // The collection is created into a temporary variable with its parameterless constructor, then Add is called for each element, and for each element of the
    // sources of the spread elements, as in a foreach statement.
    private void WriteClassCollection(DafnyWriter writer, IOperation creation, INamedTypeSymbol type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        BodyContext Context = GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        IMethodSymbol? Constructor = type.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        if (Constructor is null || FindAddMethod(type) is not IMethodSymbol Add)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection {creation.Syntax} is of the class {type.ToDisplayString()}, which doesn't have a parameterless constructor and an Add method.", CreationLocation);

        if (type.DeclaringSyntaxReferences.IsEmpty && (!framework.TryGetType(type.OriginalDefinition, out _) || !framework.IsDeclaredMethod(Constructor.OriginalDefinition)))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The constructor {Constructor.ToDisplayString()} has no source, and is not declared in the CAWD framework.", CreationLocation, Constructor);

        DafnyWriter Creation = new();

        RequireType(type);
        Creation.Write("new", counterpart);
        Creation.WriteSpace();
        Creation.Write(GetTypeName(type, IdentifierKind.Class, CreationLocation), counterpart);
        WriteTypeArguments(Creation, type, counterpart, CreationLocation);
        Creation.Write(".", counterpart);
        Creation.Write(GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(Constructor.OriginalDefinition), type.Name, CreationLocation), counterpart);
        Creation.WriteText("()", counterpart);

        DafnyWriter Temporary = WriteValueTemporary(Context, Creation, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, CreationLocation);

        foreach ((IOperation Value, bool IsSpread, Counterpart PartCounterpart) in partList)
        {
            if (IsSpread)
            {
                WriteSpreadAdds(Context, Temporary, Add, Value, PartCounterpart);
                continue;
            }

            DafnyWriter Element = new();

            WriteValue(Element, Value);
            WriteAdd(Context, Temporary, Add, Element, PartCounterpart, Value.Syntax.GetLocation());
        }

        writer.Append(Temporary);
    }

    // The instance Add method with one parameter of the element type of the class, declared by the class or a base class.
    private static IMethodSymbol? FindAddMethod(INamedTypeSymbol type)
    {
        if (GetEnumerableElementType(type) is not ITypeSymbol ElementType)
            return null;

        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
        {
            IMethodSymbol? Add = Current.GetMembers(AddName).OfType<IMethodSymbol>().FirstOrDefault(p => !p.IsStatic && p.Parameters.Length == 1 && p.Parameters[0].Type.Equals(ElementType, SymbolEqualityComparer.Default));

            if (Add is not null)
                return Add;
        }

        return null;
    }

    // The type T of the IEnumerable<T> interface of a type, or of the type itself.
    private static ITypeSymbol? GetEnumerableElementType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol Array)
            return Array.ElementType;

        IEnumerable<INamedTypeSymbol> CandidateList = type is INamedTypeSymbol Named ? [Named, .. type.AllInterfaces] : type.AllInterfaces;

        return CandidateList.FirstOrDefault(p => p.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];
    }

    // <<temporary>>.<<#add>>(<<element>>);, as an expression statement.
    private void WriteAdd(BodyContext context, DafnyWriter temporary, IMethodSymbol add, DafnyWriter element, Counterpart counterpart, Location location)
    {
        IMethodSymbol Method = ResolveMember(add, location);
        DafnyWriter Call = new();

        Call.Append(temporary);
        Call.Write(".", counterpart);
        Call.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(add.OriginalDefinition)), add.Name, location), counterpart);
        WriteAccessorTypeArguments(Call, add, counterpart, location);
        Call.Write("(", counterpart);
        Call.Append(element);
        Call.Write(")", counterpart);
        WriteAddStatement(context, Method, add.ReturnType, Call, counterpart);
    }

    // The statement foreach (var <<item>> in <<source>>) <<temporary>>.Add(<<item>>);, as specified for a foreach statement, where the iteration variable is a
    // temporary variable.
    private void WriteSpreadAdds(BodyContext context, DafnyWriter temporary, IMethodSymbol add, IOperation source, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;
        IOperation Source = StripImplicitConversion(source);
        ITypeSymbol SourceType = GetDeclaredType(Source);
        Location SourceLocation = source.Syntax.GetLocation();
        bool IsArray = SourceType is IArrayTypeSymbol { Rank: 1 };
        ITypeSymbol ElementType = (IsLinqChain(Source) ? GetEnumerableElementType(Source.Type ?? SourceType) : GetEnumerableElementType(SourceType)) ?? add.Parameters[0].Type;
        string Suffix = (++context.ForeachCount).ToString(CultureInfo.InvariantCulture);
        string Sequence = $"q_{Suffix}";
        string Index = $"j_{Suffix}";
        DafnyWriter Value = new();

        if (IsArray)
            WriteValue(Value, Source);
        else if (!TryWriteSequence(Value, Source, counterpart))
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {source.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", SourceLocation);

        Writer.Write("{", counterpart);
        Writer.WriteLine();
        Writer.Indent();
        Writer.WriteText($"var {Sequence}: ", counterpart);

        if (IsArray)
            WriteType(Writer, SourceType, counterpart, SourceLocation);
        else
            WriteSequenceType(Writer, ElementType, counterpart, SourceLocation);

        Writer.WriteText(" := ", counterpart);
        Writer.Append(Value);
        Writer.Write(";", counterpart);
        Writer.WriteLine();
        Writer.WriteText($"var {Index}: int := 0;", counterpart);
        Writer.WriteLine();
        Writer.WriteText(IsArray ? $"while {Index} < ArrayLength({Sequence}) as int" : $"while {Index} < |{Sequence}|", counterpart);
        Writer.WriteLine();
        WriteInBlock(Writer, counterpart, () =>
        {
            string Item = context.CreateTemporary();
            DafnyWriter ItemValue = new();

            Writer.WriteText($"var {Item}: ", counterpart);
            WriteType(Writer, ElementType, counterpart, SourceLocation);
            Writer.WriteText($" := {Sequence}[{Index}];", counterpart);
            Writer.WriteLine();
            Writer.WriteText($"{Index} := {Index} + 1;", counterpart);
            Writer.WriteLine();
            ItemValue.WriteText(Item, counterpart);
            WriteAdd(context, temporary, add, ItemValue, counterpart, SourceLocation);
        });
        Writer.Unindent();
        Writer.Write("}", counterpart);
        Writer.WriteLine();
    }
}
