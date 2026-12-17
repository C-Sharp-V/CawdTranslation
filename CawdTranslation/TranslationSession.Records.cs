namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the members that C# generates for records and readonly record structures: the properties of positional parameters, the equality function and the constructor of <see langword="with"/> expressions (see the Records section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string EquatableName = "System.IEquatable`1";

    /// <summary>
    /// Gets whether an interface of a type is the <c>IEquatable&lt;T&gt;</c> interface that C# adds to a record or a readonly record structure, which is not one of its bases in the translation.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="interfaceType">The interface.</param>
    /// <returns><see langword="true"/> if the interface is added by C#; otherwise, <see langword="false"/>.</returns>
    public bool IsGeneratedRecordInterface(INamedTypeSymbol type, INamedTypeSymbol interfaceType)
        => type.IsRecord &&
           AttributeRules.GetFullName(interfaceType.OriginalDefinition) == EquatableName &&
           interfaceType.TypeArguments[0].Equals(type, SymbolEqualityComparer.Default) &&
           FindBaseSyntax([.. DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type)], interfaceType) is null;

    // A record must not derive from a record, be abstract, nor declare its copy constructor or its equality operators.
    private static void CheckRecord(INamedTypeSymbol type, Location location)
    {
        if (type.BaseType is INamedTypeSymbol { IsRecord: true })
            throw UnsupportedException.Create(UnsupportedCode.RecordInheritance, $"The record {type.ToDisplayString()} derives from the record {type.BaseType.ToDisplayString()}.", location);

        if (type.IsAbstract)
            throw UnsupportedException.Create(UnsupportedCode.AbstractRecord, $"The record {type.ToDisplayString()} is abstract.", location);

        foreach (IMethodSymbol Method in type.GetMembers().OfType<IMethodSymbol>().Where(p => !p.IsImplicitlyDeclared))
        {
            bool IsCopyConstructor = Method.MethodKind == MethodKind.Constructor && Method.Parameters.Length == 1 && Method.Parameters[0].Type.Equals(type, SymbolEqualityComparer.Default);

            if (IsCopyConstructor || Method.MethodKind == MethodKind.UserDefinedOperator)
                throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The record {type.ToDisplayString()} declares its own {(IsCopyConstructor ? "copy constructor" : "equality operators")}.", DeclarationRules.GetLocation(Method));
        }
    }

    // The get accessor of the property of a positional parameter is a pure getter that returns its backing field. It has no set accessor, only an init accessor.
    private void WritePositionalProperties(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        foreach (TypeDeclarationSyntax Part in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type))
        {
            foreach (ParameterSyntax Parameter in Part.ParameterList?.Parameters ?? default)
            {
                if (DeclarationRules.GetPositionalProperty(type, Parameter) is not IPropertySymbol { GetMethod: IMethodSymbol Getter } Property)
                    continue;

                Counterpart NameCounterpart = Counterpart.Of(Parameter.Identifier);
                string Name = GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(Getter)), Getter.Name, Parameter.Identifier.GetLocation());
                bool IsOwnRoot = GetRootMethod(Getter).Equals(Getter.OriginalDefinition, SymbolEqualityComparer.Default);

                WriteSeparator(writer, ref isFirst);
                WriteFunctionHeader(writer, Name, Property.Type, Parameter.Identifier, Parameter.Type, Getter, isStateFree: IsOwnRoot);
                WriteBackingFieldBody(writer, Property, NameCounterpart);
            }
        }
    }

    // static predicate <<#name>>(<<#left>>: <<#trait>>?, <<#right>>: <<#trait>>?) compares the instance fields of two records, or of two structures.
    private void WriteEqualityFunction(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart, Location location, ref bool isFirst)
    {
        IMethodSymbol Operator = type.GetMembers(OperatorRules.EqualityOperatorName).OfType<IMethodSymbol>().First();
        bool IsStructure = type.TypeKind == TypeKind.Struct;
        string Left = GetParameterName(Operator.Parameters[0]);
        string Right = GetParameterName(Operator.Parameters[1]);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type);
        IMethodSymbol? DeclaredEquals = DeclarationRules.GetDeclaredEquals(type);
        List<IOperation>? EqualityList = DeclaredEquals is null ? null : GetCustomEquality(type, DeclaredEquals);

        foreach (InstanceField Field in FieldList.Where(p => EqualityList is null && !IsEqualitySupported(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.RecordFieldWithoutEquality, $"The field {Field.Member.Name} of {type.ToDisplayString()} has a type whose == is not supported.", Field.Identifier.GetLocation());

        WriteSeparator(writer, ref isFirst);
        writer.WriteText("static predicate ", nameCounterpart);
        writer.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(Operator), Operator.Name, location), nameCounterpart);
        writer.Write("(", nameCounterpart);
        WriteEqualityParameter(writer, type, Left, nameCounterpart, location, IsStructure);
        writer.WriteText(", ", nameCounterpart);
        WriteEqualityParameter(writer, type, Right, nameCounterpart, location, IsStructure);
        writer.Write(")", nameCounterpart);
        writer.WriteLine();

        if (!IsStateFreeRecordEquality(type))
        {
            writer.Indent();
            writer.WriteText("reads *", nameCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (!IsStructure)
            writer.WriteText($"{Left} == {Right} || ({Left} != null && {Right} != null && ", nameCounterpart);

        // The expression of the Equals method that the record declares replaces the comparison of the fields.
        if (DeclaredEquals is not null && EqualityList is not null)
            WriteCustomEquality(writer, DeclaredEquals, EqualityList, Left, Right, nameCounterpart);
        else if (FieldList.Count == 0)
            writer.Write("true", nameCounterpart);

        for (int i = 0; EqualityList is null && i < FieldList.Count; i++)
        {
            string FieldName = GetFieldName(FieldList[i].Member);

            if (i > 0)
                writer.WriteText(" && ", nameCounterpart);

            WriteEquality(writer, FieldList[i].Type, p => p.WriteText($"{Left}.{FieldName}", nameCounterpart), p => p.WriteText($"{Right}.{FieldName}", nameCounterpart), nameCounterpart, location);
        }

        if (!IsStructure)
            writer.Write(")", nameCounterpart);

        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    private void WriteEqualityParameter(DafnyWriter writer, INamedTypeSymbol type, string name, Counterpart nameCounterpart, Location location, bool isStructure)
    {
        writer.Write(name, nameCounterpart);
        writer.WriteText(": ", nameCounterpart);

        // The parameters of a type with invariants have its subset type, as any value of the type, so that the comparison can rely on the invariant.
        if (HasInvariants(type))
        {
            writer.Write(GetTypeName(type, isStructure ? IdentifierKind.InvariantSubset : IdentifierKind.NullableInvariantSubset, location), nameCounterpart);
        }
        else
        {
            writer.Write(GetTypeName(type, isStructure ? IdentifierKind.Datatype : IdentifierKind.Trait, location), nameCounterpart);

            if (!isStructure)
                writer.Write("?", nameCounterpart);
        }

        WriteTypeArguments(writer, type, nameCounterpart, location);
    }

    // The constructor of with expressions assigns all the instance fields of the record from its parameters.
    private void WriteWithConstructor(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart, ref bool isFirst)
    {
        IMethodSymbol CopyConstructor = type.InstanceConstructors.First(DeclarationRules.IsGeneratedCopyConstructor);
        string CopyId = Identifiers.GetMemberId(CopyConstructor);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type);
        List<string> ParameterNameList = [.. FieldList.Select(p => GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(CopyId, p.Member.Name), p.Member.Name, p.Identifier.GetLocation()))];

        WriteSeparator(writer, ref isFirst);
        writer.WriteText("constructor ", nameCounterpart);
        writer.Write(GetName(IdentifierKind.Constructor, CopyId, type.Name, DeclarationRules.GetLocation(type)), nameCounterpart);
        writer.Write("(", nameCounterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", nameCounterpart);

            writer.Write(ParameterNameList[i], nameCounterpart);
            writer.WriteText(": ", nameCounterpart);
            WriteType(writer, FieldList[i].Type, nameCounterpart, FieldList[i].Identifier.GetLocation());
        }

        writer.Write(")", nameCounterpart);
        writer.WriteLine();
        WriteFrame(writer, nameCounterpart);

        // The constructor of a with expression on a record with invariants cannot prove the invariant: it states the values of the fields instead.
        if (HasInvariants(type))
        {
            writer.Indent();

            for (int i = 0; i < FieldList.Count; i++)
            {
                writer.WriteText("ensures this.", nameCounterpart);
                writer.Write(GetFieldName(FieldList[i].Member), nameCounterpart);
                writer.WriteText($" == {ParameterNameList[i]}", nameCounterpart);
                writer.WriteLine();
            }

            writer.Unindent();
        }

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        for (int i = 0; i < FieldList.Count; i++)
        {
            writer.Write(GetFieldName(FieldList[i].Member), nameCounterpart);
            writer.WriteText($" := {ParameterNameList[i]};", nameCounterpart);
            writer.WriteLine();
        }

        writer.WriteText("new;", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }
}
