namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the parts of the functions of pure getters and pure methods (see the Pure Getters and Pure Methods sections of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="guards">Translates argument guards.</param>
/// <param name="calls">Writes the contract helpers on calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class FunctionWriter(DafnyNames names, ContractConditions conditions, MethodAnalysis analysis, TypeWriter types, TranslationState state, ContractWriter contracts, GuardWriter guards, NamedCallWriter calls, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the header of the function of a getter, followed by its clauses.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The name of the function.</param>
    /// <param name="type">The type of the property.</param>
    /// <param name="syntax">The declaration of the property.</param>
    /// <param name="getter">The getter.</param>
    /// <param name="isStateFree">Whether the getter reads no mutable state.</param>
    /// <exception cref="UnsupportedException">The type of the property is not supported.</exception>
    public void WriteFunctionHeader(DafnyWriter writer, string name, ITypeSymbol type, PropertyDeclarationSyntax syntax, IMethodSymbol getter, bool isStateFree)
        => WriteFunctionHeader(writer, name, type, syntax.Identifier, syntax.Type, getter, isStateFree);

    /// <summary>
    /// Writes the header of the function of a getter, for a property declared by its identifier and its type, such as the property of a positional parameter of a record.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The name of the function.</param>
    /// <param name="type">The type of the property.</param>
    /// <param name="identifier">The identifier of the property.</param>
    /// <param name="typeSyntax">The type in the source, or <see langword="null"/> if it is implicit.</param>
    /// <param name="getter">The getter.</param>
    /// <param name="isStateFree">Whether the getter reads no mutable state.</param>
    /// <exception cref="UnsupportedException">The type of the property is not supported.</exception>
    public void WriteFunctionHeader(DafnyWriter writer, string name, ITypeSymbol type, SyntaxToken identifier, TypeSyntax? typeSyntax, IMethodSymbol getter, bool isStateFree)
    {
        Counterpart NameCounterpart = Counterpart.Of(identifier);

        writer.Write("function", NameCounterpart);
        writer.WriteSpace();
        writer.Write(name, NameCounterpart);
        writer.WriteText("(): ", NameCounterpart);
        WriteFunctionResultType(writer, type, typeSyntax is null ? NameCounterpart : Counterpart.Of(typeSyntax), identifier.GetLocation(), getter, NameCounterpart);
        writer.WriteLine();
        contracts.WriteRequiresClauses(writer, getter, isFunction: true);
        WriteFunctionTail(writer, getter, isStateFree, NameCounterpart);
    }

    /// <summary>
    /// Writes the type of the result of a function, <c>&lt;&lt;type&gt;&gt;</c>, or <c>(result: &lt;&lt;type&gt;&gt;)</c> if it has postconditions, which name the result.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="typeCounterpart">The counterpart of the type.</param>
    /// <param name="location">The location for errors.</param>
    /// <param name="getter">The getter or the method.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public void WriteFunctionResultType(DafnyWriter writer, ITypeSymbol type, Counterpart typeCounterpart, Location location, IMethodSymbol getter, Counterpart nameCounterpart)
    {
        bool HasPostconditions = conditions.GetBoundConditions(getter).Any(p => p.Condition.IsPostcondition) || contracts.HasAttributeEnsuresClauses(getter);

        if (HasPostconditions)
            writer.WriteText($"({ContractConditions.ResultKeyword}: ", nameCounterpart);

        types.WriteType(writer, type, typeCounterpart, location);

        if (HasPostconditions)
            writer.Write(")", nameCounterpart);
    }

    /// <summary>
    /// Writes the body of the function of a pure getter: its expression, or the backing field of an auto-property.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The property.</param>
    /// <param name="getter">The getter.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the property.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    /// <remarks>
    /// The body of a pure getter: its expression, or the backing field of an auto-property.
    /// </remarks>
    public void WritePureGetterBody(DafnyWriter writer, IPropertySymbol property, IMethodSymbol getter, Counterpart nameCounterpart)
    {
        if (analysis.GetPureGetterExpression(getter) is not IOperation Expression)
        {
            WriteBackingFieldBody(writer, property, nameCounterpart);
            return;
        }

        WriteFunctionBody(writer, getter, Expression, nameCounterpart);
    }

    /// <summary>
    /// Writes the body of the function of a getter that reads the backing field of its property.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The property.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the property.</param>
    public void WriteBackingFieldBody(DafnyWriter writer, IPropertySymbol property, Counterpart nameCounterpart)
    {
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText("this.", nameCounterpart);
        writer.Write(names.GetFieldName(property), nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    /// <summary>
    /// Writes the clauses of a function: its <c>requires</c> clauses, <c>reads *</c> unless the function is state-free, and its <c>ensures</c> clauses.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The getter or the method.</param>
    /// <param name="isStateFree">Whether the function reads no mutable state.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    public void WriteFunctionTail(DafnyWriter writer, IMethodSymbol member, bool isStateFree, Counterpart nameCounterpart)
    {
        if (!isStateFree)
        {
            writer.Indent();
            writer.WriteText("reads *", nameCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }

        contracts.WriteEnsuresClauses(writer, member, isThrowing: false, isFunction: true);
    }

    /// <summary>
    /// Writes the body of the function of a pure method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the method.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    public void WritePureMethodBody(DafnyWriter writer, IMethodSymbol method, Counterpart nameCounterpart)
    {
        if (analysis.GetPureGetterExpression(method) is not IOperation Expression)
            throw new InvalidOperationException($"The pure method {method.ToDisplayString()} has no expression.");

        WriteFunctionBody(writer, method, Expression, nameCounterpart);
    }

    // { <<guards>> <<expression>> }, the body of a function.
    private void WriteFunctionBody(DafnyWriter writer, IMethodSymbol member, IOperation expression, Counterpart nameCounterpart)
    {
        state.FunctionBoundCount = 0;
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        state.IsInFunction = true;

        try
        {
            calls.WriteSafetyFacts(writer, [.. MethodAnalysis.GetFunctionGuards(member), expression.Syntax], nameCounterpart);

            foreach (StatementSyntax Guard in MethodAnalysis.GetFunctionGuards(member))
                guards.WriteFunctionGuard(writer, member, Guard);

            valueWriter.WriteValue(writer, expression);
        }
        finally
        {
            state.IsInFunction = false;
        }

        writer.WriteLine();
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }
}
