namespace CSharpV.Cawd.Translation;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using CSharpV.Cawd.Translation.Statements;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the dispatchers of the members whose types differ in nullable annotations from those of the member they override or implement (see the Nullable Annotations section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="parameterLists">Translates parameters.</param>
/// <param name="methodParts">Translates the parts of methods: type parameters, return values and bodies, with the methods of the local functions that they declare.</param>
/// <param name="functions">Translates the parts of the functions of pure getters and pure methods.</param>
internal sealed class DispatcherWriter(DafnyNames names, ParameterWriter parameterLists, MethodPartWriter methodParts, FunctionWriter functions)
{
    private const string DisallowNullName = "System.Diagnostics.CodeAnalysis.DisallowNullAttribute";

    /// <summary>
    /// Writes the dispatcher method of a method whose types differ from those of the method it overrides or implements: it has the types of that method, and calls
    /// the implementation method, which has the types of the C# method. Dafny checks the conversions of the arguments and of the return value, except for a
    /// parameter of the implemented method with the DisallowNull attribute, which is assumed not to be null.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="method">The method.</param>
    /// <param name="syntax">The parameter list and type parameters of the method, or <see langword="null"/> for an accessor.</param>
    /// <param name="signature">The method that it overrides or implements.</param>
    /// <param name="name">The name of the dispatcher method.</param>
    /// <param name="implementationName">The name of the implementation method.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the method.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    public void WriteAnnotationDispatcher(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax? syntax, IMethodSymbol signature, string name, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        methodParts.WriteMethodTypeParameters(writer, method, syntax?.TypeParameterList, nameCounterpart);
        parameterLists.WriteParameters(writer, method, syntax?.ParameterList, typeSource: signature);
        methodParts.WriteReturns(writer, TypeRules.GetResultType(signature), [], syntax is null ? nameCounterpart : Counterpart.Of(syntax.ReturnType), syntax?.ReturnType.GetLocation() ?? DeclarationRules.GetLocation(method), isThrowing);
        writer.WriteLine();
        BodyText.WriteFrame(writer, nameCounterpart);
        WriteResultClause(writer, method, signature, isThrowing ? "ensures result.Normal? ==> (result.value != null)" : "ensures result != null", nameCounterpart);
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        WriteNotNullAssumptions(writer, method, signature, nameCounterpart);
        WriteImplementationCall(writer, method, implementationName, nameCounterpart, isThrowing);
        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // assume {:axiom} <<parameter>> != null; for each parameter with the DisallowNull attribute.
    private void WriteNotNullAssumptions(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature, Counterpart nameCounterpart)
    {
        for (int i = 0; i < method.Parameters.Length; i++)
            if (signature.OriginalDefinition.Parameters[i].GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == DisallowNullName))
                WriteLine(writer, $"assume {{:axiom}} {names.GetParameterName(method.Parameters[i])} != null;", nameCounterpart);
    }

    private void WriteImplementationCall(DafnyWriter writer, IMethodSymbol method, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        string TypeArguments = method.TypeParameters.IsEmpty ? string.Empty : $"<{string.Join(", ", method.TypeParameters.Select(p => names.GetTypeParameterName(p, DeclarationRules.GetLocation(p))))}>";
        string Call = $"{implementationName}{TypeArguments}({string.Join(", ", method.Parameters.Select(names.GetParameterName))})";

        // The value of an outcome is converted only when it is not an exception.
        if (isThrowing && TypeRules.GetResultType(method) is not null)
        {
            WriteLine(writer, $"var h_1 := {Call};", nameCounterpart);
            WriteLine(writer, "result := if h_1.Thrown? then Thrown(h_1.exception) else Normal(h_1.value);", nameCounterpart);
        }
        else
        {
            WriteLine(writer, isThrowing || TypeRules.GetResultType(method) is not null ? $"result := {Call};" : $"{Call};", nameCounterpart);
        }
    }

    /// <summary>
    /// Writes the dispatcher function of a pure getter: it has the type of the getter that it overrides or implements, and its body calls the implementation function, which has the type of the property.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="syntax">The declaration of the property.</param>
    /// <param name="getter">The getter.</param>
    /// <param name="signature">The getter that it overrides or implements.</param>
    /// <param name="name">The name of the dispatcher function.</param>
    /// <param name="implementationName">The name of the implementation function.</param>
    /// <exception cref="UnsupportedException">The type of the property is not supported.</exception>
    /// <remarks>
    /// The dispatcher function of a pure getter whose type differs from that of the getter it overrides or implements: it has the type of that getter, and its
    /// body calls the implementation function, which has the type of the property. Dafny checks the conversion of the value.
    /// </remarks>
    public void WriteAnnotationFunctionDispatcher(DafnyWriter writer, PropertyDeclarationSyntax syntax, IMethodSymbol getter, IMethodSymbol signature, string name, string implementationName)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);

        functions.WriteFunctionHeader(writer, name, signature.ReturnType, syntax, getter, isStateFree: false);
        WriteResultClause(writer, getter, signature, $"ensures {name}() != null", NameCounterpart);
        writer.Write("{", NameCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteLine(writer, $"{implementationName}()", NameCounterpart);
        writer.Unindent();
        writer.Write("}", NameCounterpart);
        writer.WriteLine();
    }

    // The result of the implementation method cannot be null, while that of the dispatcher can.
    private static void WriteResultClause(DafnyWriter writer, IMethodSymbol method, IMethodSymbol signature, string clause, Counterpart counterpart)
    {
        if (!CatalogClauseWriter.IsResultNeverNull(method, signature))
            return;

        writer.Indent();
        WriteLine(writer, clause, counterpart);
        writer.Unindent();
    }

    private static void WriteLine(DafnyWriter writer, string text, Counterpart counterpart)
    {
        writer.WriteText(text, counterpart);
        writer.WriteLine();
    }
}
