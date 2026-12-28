namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the parameters of methods, constructors and lambdas.
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="sequences">Translates sequences and LINQ calls.</param>
internal sealed class ParameterWriter(DafnyNames names, MethodAnalysis analysis, TypeWriter types, SequenceWriter sequences)
{
    /// <summary>
    /// Writes the parameters of a method or a constructor, in parentheses. An <see langword="out"/> parameter is left out, and a <see langword="ref"/> parameter is written with the name of its incoming value (see the Reference Parameters section).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method or the constructor.</param>
    /// <param name="syntax">The parameter list in the source, or <see langword="null"/> for an implicit constructor.</param>
    /// <param name="extraParameters">The parameters added after those of the method, such as the members of an initializer constructor, if any.</param>
    /// <param name="typeSource">The method whose parameter types are written instead of those of the method, such as the method that it implements, if any.</param>
    /// <exception cref="UnsupportedException">A parameter has a modifier that is not supported.</exception>
    public void WriteParameters(DafnyWriter writer, IMethodSymbol method, ParameterListSyntax? syntax, List<(string Name, ITypeSymbol Type, Counterpart Counterpart)>? extraParameters = null, IMethodSymbol? typeSource = null)
    {
        Counterpart ListCounterpart = syntax is null ? CounterpartRules.CounterpartOf(method.ContainingType) : Counterpart.Of(syntax.OpenParenToken);
        bool IsFirst = true;

        writer.Write("(", ListCounterpart);

        for (int i = 0; i < method.Parameters.Length; i++)
        {
            IParameterSymbol Parameter = method.Parameters[i];

            CheckParameter(method, Parameter);

            if (Parameter.RefKind == RefKind.Out)
                continue;

            if (!IsFirst)
            {
                writer.Write(",", syntax is null ? ListCounterpart : Counterpart.Of(syntax.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            IsFirst = false;
            WriteParameter(writer, Parameter, syntax?.Parameters[i], typeSource?.Parameters[i].Type ?? Parameter.Type);
        }

        foreach ((string Name, ITypeSymbol Type, Counterpart Counterpart) in extraParameters ?? [])
        {
            if (!IsFirst)
                writer.WriteText(", ", Counterpart);

            IsFirst = false;
            writer.Write(Name, Counterpart);
            writer.WriteText(": ", Counterpart);
            types.WriteType(writer, Type, Counterpart, Location.None);
        }

        writer.Write(")", syntax is null ? ListCounterpart : Counterpart.Of(syntax.CloseParenToken));
    }

    /// <summary>
    /// Writes a parameter, <c>&lt;&lt;#name&gt;&gt;: &lt;&lt;type&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="parameter">The parameter.</param>
    /// <param name="syntax">The parameter in the source, or <see langword="null"/> if it is implicit.</param>
    /// <param name="type">The type to write.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public void WriteParameter(DafnyWriter writer, IParameterSymbol parameter, ParameterSyntax? syntax, ITypeSymbol type)
    {
        Counterpart NameCounterpart = syntax is null ? CounterpartRules.CounterpartOf(parameter) : Counterpart.Of(syntax.Identifier);

        writer.Write(parameter.RefKind == RefKind.Ref ? names.GetIncomingName(parameter) : names.GetParameterName(parameter), NameCounterpart);
        writer.Write(":", NameCounterpart);
        writer.WriteSpace();

        Counterpart TypeCounterpart = syntax?.Type is TypeSyntax Type ? Counterpart.Of(Type) : NameCounterpart;

        // A sequence parameter is the sequence of its argument, evaluated at the call.
        if (analysis.IsSequenceParameter(parameter) && type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] })
            sequences.WriteSequenceParameterType(writer, ElementType, TypeCounterpart, DeclarationRules.GetLocation(parameter));
        else if (MethodAnalysis.IsCopiedSequenceParameter(parameter) && type is INamedTypeSymbol { TypeArguments: [ITypeSymbol CopiedType] })
            types.WriteSequenceType(writer, CopiedType, TypeCounterpart, DeclarationRules.GetLocation(parameter));
        else
            types.WriteType(writer, type, TypeCounterpart, DeclarationRules.GetLocation(parameter));
    }

    // A constructor cannot have out or ref parameters, since a Dafny constructor has no return values.
    private static void CheckParameter(IMethodSymbol method, IParameterSymbol parameter)
    {
        Location ParameterLocation = DeclarationRules.GetLocation(parameter);

        // The attributes of a parameter without source, such as those that the compiler emits for nullable annotations, are not written by the developer.
        if (!parameter.DeclaringSyntaxReferences.IsEmpty)
            SupportRules.CheckAttributes(parameter, AttributeTarget.Parameter);

        // An out parameter is implicitly scoped. The scoped modifier of a span only restricts where the span escapes, and is ignored.
        if ((parameter.ScopedKind != ScopedKind.None && parameter.RefKind != RefKind.Out && !SpanWriter.IsScopedSpan(parameter)) || (parameter.IsParams && !TypeRules.IsSupportedParamsType(parameter.Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The modifier of the parameter {parameter.Name} is not supported.", ParameterLocation);

        if (method.MethodKind == MethodKind.Constructor && DeclarationRules.IsReferenceParameter(parameter))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedParameterModifier, $"The {(parameter.RefKind == RefKind.Out ? "out" : "ref")} parameter {parameter.Name} of the constructor {method.ToDisplayString()} is not supported.", ParameterLocation);
    }
}
