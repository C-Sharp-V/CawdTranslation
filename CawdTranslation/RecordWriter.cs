namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the members that C# generates for records: the properties of positional parameters, the equality and the copy of <see langword="with"/> expressions (see the Records section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="functions">Translates the parts of functions.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class RecordWriter(DafnyNames names, MethodAnalysis analysis, InvariantConditions invariants, TypeWriter types, EqualityWriter equalities, TranslationState state, FunctionWriter functions, IValueWriter valueWriter)
{
    private const string EqualityContractName = "EqualityContract";

    /// <summary>
    /// Writes the functions of the properties of the positional parameters of a record, which return their backing fields.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The record.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    /// <exception cref="UnsupportedException">The type of a parameter is not supported.</exception>
    public void WritePositionalProperties(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        foreach (TypeDeclarationSyntax Part in DeclarationRules.GetDeclarations<TypeDeclarationSyntax>(type))
        {
            foreach (ParameterSyntax Parameter in Part.ParameterList?.Parameters ?? default)
            {
                if (DeclarationRules.GetPositionalProperty(type, Parameter) is not IPropertySymbol { GetMethod: IMethodSymbol Getter } Property)
                    continue;

                Counterpart NameCounterpart = Counterpart.Of(Parameter.Identifier);
                string Name = names.GetName(IdentifierKind.Method, names.GetMethodSignature(Getter), Getter.Name, Parameter.Identifier.GetLocation());
                bool IsOwnRoot = names.GetRootMethod(Getter).Equals(Getter.OriginalDefinition, SymbolEqualityComparer.Default);

                BodyText.WriteSeparator(writer, ref isFirst);
                functions.WriteFunctionHeader(writer, Name, Property.Type, Parameter.Identifier, Parameter.Type, Getter, isStateFree: IsOwnRoot);
                functions.WriteBackingFieldBody(writer, Property, NameCounterpart);
            }
        }
    }

    /// <summary>
    /// Writes the function that compares the instance fields of two records, or of two structures.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    /// <param name="location">The location for errors.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    /// <exception cref="UnsupportedException">The equality is not supported.</exception>
    /// <remarks>
    /// static predicate &lt;&lt;#name&gt;&gt;(&lt;&lt;#left&gt;&gt;: &lt;&lt;#trait&gt;&gt;?, &lt;&lt;#right&gt;&gt;: &lt;&lt;#trait&gt;&gt;?) compares the instance fields of two records, or of two structures.
    /// </remarks>
    public void WriteEqualityFunction(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart, Location location, ref bool isFirst)
    {
        IMethodSymbol Operator = type.GetMembers(OperatorRules.EqualityOperatorName).OfType<IMethodSymbol>().First();
        IMethodSymbol? DeclaredEquals = DeclarationRules.GetDeclaredEquals(type);
        List<IOperation>? EqualityList = DeclaredEquals is null ? null : GetCustomEquality(type, DeclaredEquals);

        foreach (InstanceField Field in DeclarationRules.GetInstanceFields(type).Where(p => EqualityList is null && !equalities.IsEqualitySupported(p.Type)))
            throw UnsupportedException.Create(UnsupportedCode.RecordFieldWithoutEquality, $"The field {Field.Member.Name} of {type.ToDisplayString()} has a type whose == is not supported.", Field.Identifier.GetLocation());

        BodyText.WriteSeparator(writer, ref isFirst);
        WriteEqualitySignature(writer, type, Operator, nameCounterpart, location);
        WriteEqualityBody(writer, type, Operator, DeclaredEquals, EqualityList, nameCounterpart, location);
    }

    // The null checks of a record, then the comparison. The expression of the Equals method that the record declares replaces the comparison of the fields.
    private void WriteEqualityBody(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol equality, IMethodSymbol? declaredEquals, List<IOperation>? equalityList, Counterpart nameCounterpart, Location location)
    {
        bool IsStructure = type.TypeKind == TypeKind.Struct;
        string Left = names.GetParameterName(equality.Parameters[0]);
        string Right = names.GetParameterName(equality.Parameters[1]);

        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        if (!IsStructure)
            writer.WriteText($"{Left} == {Right} || ({Left} != null && {Right} != null && ", nameCounterpart);

        if (declaredEquals is not null && equalityList is not null)
            WriteCustomEquality(writer, declaredEquals, equalityList, Left, Right, nameCounterpart);
        else
            WriteFieldEqualities(writer, DeclarationRules.GetInstanceFields(type), Left, Right, nameCounterpart, location);

        if (!IsStructure)
            writer.Write(")", nameCounterpart);

        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // static predicate <<#name>>(<<#left>>: <<#trait>>?, <<#right>>: <<#trait>>?), with a reads clause if a field can change.
    private void WriteEqualitySignature(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol equality, Counterpart nameCounterpart, Location location)
    {
        bool IsStructure = type.TypeKind == TypeKind.Struct;

        writer.WriteText("static predicate ", nameCounterpart);
        writer.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(equality), equality.Name, location), nameCounterpart);
        writer.Write("(", nameCounterpart);
        WriteEqualityParameter(writer, type, names.GetParameterName(equality.Parameters[0]), nameCounterpart, location, IsStructure);
        writer.WriteText(", ", nameCounterpart);
        WriteEqualityParameter(writer, type, names.GetParameterName(equality.Parameters[1]), nameCounterpart, location, IsStructure);
        writer.Write(")", nameCounterpart);
        writer.WriteLine();

        if (!analysis.IsStateFreeRecordEquality(type))
        {
            writer.Indent();
            writer.WriteText("reads *", nameCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }
    }

    // <<left>>.<<field1>> == <<right>>.<<field1>> && ..., or true without fields.
    private void WriteFieldEqualities(DafnyWriter writer, List<InstanceField> fieldList, string left, string right, Counterpart nameCounterpart, Location location)
    {
        if (fieldList.Count == 0)
            writer.Write("true", nameCounterpart);

        for (int i = 0; i < fieldList.Count; i++)
        {
            string FieldName = names.GetFieldName(fieldList[i].Member);

            if (i > 0)
                writer.WriteText(" && ", nameCounterpart);

            equalities.WriteEquality(writer, fieldList[i].Type, p => p.WriteText($"{left}.{FieldName}", nameCounterpart), p => p.WriteText($"{right}.{FieldName}", nameCounterpart), nameCounterpart, location);
        }
    }

    /// <summary>
    /// Writes the constructor of <see langword="with"/> expressions, which assigns all the instance fields of the record from its parameters.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The record.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the record.</param>
    /// <param name="isFirst">Whether no member was written yet.</param>
    /// <exception cref="UnsupportedException">The type of a field is not supported.</exception>
    public void WriteWithConstructor(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart, ref bool isFirst)
    {
        IMethodSymbol CopyConstructor = type.InstanceConstructors.First(DeclarationRules.IsGeneratedCopyConstructor);
        string CopyId = Identifiers.GetMemberId(CopyConstructor);
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type);
        List<string> ParameterNameList = [.. FieldList.Select(p => names.GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(CopyId, p.Member.Name), p.Member.Name, p.Identifier.GetLocation()))];

        BodyText.WriteSeparator(writer, ref isFirst);
        writer.WriteText("constructor ", nameCounterpart);
        writer.Write(names.GetName(IdentifierKind.Constructor, CopyId, type.Name, DeclarationRules.GetLocation(type)), nameCounterpart);
        writer.Write("(", nameCounterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", nameCounterpart);

            writer.Write(ParameterNameList[i], nameCounterpart);
            writer.WriteText(": ", nameCounterpart);
            types.WriteType(writer, FieldList[i].Type, nameCounterpart, FieldList[i].Identifier.GetLocation());
        }

        writer.Write(")", nameCounterpart);
        writer.WriteLine();
        BodyText.WriteFrame(writer, nameCounterpart);

        // The constructor of a with expression on a record with invariants cannot prove the invariant: it states the values of the fields instead.
        if (invariants.HasInvariants(type) || invariants.GetMutableInvariantTypes(type).Count > 0)
        {
            writer.Indent();

            for (int i = 0; i < FieldList.Count; i++)
            {
                writer.WriteText("ensures this.", nameCounterpart);
                writer.Write(names.GetFieldName(FieldList[i].Member), nameCounterpart);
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
            writer.Write(names.GetFieldName(FieldList[i].Member), nameCounterpart);
            writer.WriteText($" := {ParameterNameList[i]};", nameCounterpart);
            writer.WriteLine();
        }

        writer.WriteText("new;", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    private List<IOperation> GetCustomEquality(INamedTypeSymbol type, IMethodSymbol method)
    {
        Location MethodLocation = DeclarationRules.GetLocation(method);
        IParameterSymbol Other = method.Parameters[0];
        List<IOperation> OperandList = [];

        if (MethodAnalysis.GetFunctionGuards(method).IsEmpty && analysis.GetPureGetterExpression(method) is IOperation Expression)
            CollectConditionalAnd(Expression, OperandList);

        bool IsStructure = type.TypeKind == TypeKind.Struct;

        if (OperandList.Count == 0 || (!IsStructure && (OperandList.Count < 2 || !IsNotNullTest(OperandList[0], Other))))
            throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The Equals method of {type.ToDisplayString()} doesn't have the form {Other.Name} is not null && <<equality>>.", MethodLocation);

        List<IOperation> EqualityList = [.. OperandList.Skip(IsStructure ? 0 : 1)];

        foreach (IOperation Operand in EqualityList.Where(p => !IsEqualityContractComparison(p)))
            if (analysis.FindStatefulPart(Operand, member: null) is IOperation Part)
                throw UnsupportedException.Create(UnsupportedCode.RecordCustomEquality, $"The Equals method of {type.ToDisplayString()} contains {Part.Syntax}, which reads mutable state, has an effect, or is not supported in a lambda.", Part.Syntax.GetLocation());

        return EqualityList;
    }

    private void WriteEqualityParameter(DafnyWriter writer, INamedTypeSymbol type, string name, Counterpart nameCounterpart, Location location, bool isStructure)
    {
        writer.Write(name, nameCounterpart);
        writer.WriteText(": ", nameCounterpart);

        // The parameters of a type with invariants have its subset type, as any value of the type, so that the comparison can rely on the invariant.
        if (invariants.HasInvariants(type))
        {
            writer.Write(names.GetTypeName(type, isStructure ? IdentifierKind.InvariantSubset : IdentifierKind.NullableInvariantSubset, location), nameCounterpart);
        }
        else
        {
            writer.Write(names.GetTypeName(type, isStructure ? IdentifierKind.Datatype : IdentifierKind.Trait, location), nameCounterpart);

            if (!isStructure)
                writer.Write("?", nameCounterpart);
        }

        types.WriteTypeArguments(writer, type, nameCounterpart, location);
    }

    // The operands of the equality, separated by &&, where this is the left parameter of the function and the parameter of Equals is the right one.
    private void WriteCustomEquality(DafnyWriter writer, IMethodSymbol method, List<IOperation> equalityList, string left, string right, Counterpart counterpart)
    {
        DafnyWriter Right = new();

        Right.WriteText(right, counterpart);
        state.ParameterSubstitutionTable[method.Parameters[0]] = Right;
        state.ThisReplacement = left;

        try
        {
            for (int i = 0; i < equalityList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(" && ", counterpart);

                if (IsEqualityContractComparison(equalityList[i]))
                    writer.Write("true", Counterpart.Of(equalityList[i].Syntax));
                else
                    valueWriter.WriteValue(writer, equalityList[i]);
            }
        }
        finally
        {
            state.ThisReplacement = null;
            _ = state.ParameterSubstitutionTable.Remove(method.Parameters[0]);
        }
    }

    private static void CollectConditionalAnd(IOperation operation, List<IOperation> operandList)
    {
        if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } And)
        {
            CollectConditionalAnd(And.LeftOperand, operandList);
            CollectConditionalAnd(And.RightOperand, operandList);
        }
        else
        {
            operandList.Add(operation);
        }
    }

    // <<other>> is not null, or <<other>> != null.
    private static bool IsNotNullTest(IOperation operation, IParameterSymbol other)
        => operation switch
        {
            IIsPatternOperation { Value: IParameterReferenceOperation Value, Pattern: INegatedPatternOperation { Pattern: IConstantPatternOperation Constant } } =>
                Value.Parameter.Equals(other, SymbolEqualityComparer.Default) && OperationRules.IsNullLiteral(Constant.Value),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.NotEquals } Binary =>
                OperationRules.StripImplicitConversion(Binary.LeftOperand) is IParameterReferenceOperation Value && Value.Parameter.Equals(other, SymbolEqualityComparer.Default) && OperationRules.IsNullLiteral(OperationRules.StripImplicitConversion(Binary.RightOperand)),
            _ => false,
        };

    // EqualityContract == <<other>>.EqualityContract, always true since a record cannot derive from another record.
    private static bool IsEqualityContractComparison(IOperation operation)
        => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } Binary &&
           OperationRules.StripImplicitConversion(Binary.LeftOperand) is IPropertyReferenceOperation { Property.Name: EqualityContractName } &&
           OperationRules.StripImplicitConversion(Binary.RightOperand) is IPropertyReferenceOperation { Property.Name: EqualityContractName };
}
