namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates the methods whose parameter or return types differ, in their nullable annotations only, from those of the method that they override or implement
/// (see the Methods With Different Nullable Annotations section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string DisallowNullName = "System.Diagnostics.CodeAnalysis.DisallowNullAttribute";

    // The method whose types the dispatcher of a method takes, or null if the method has the types of the method that it overrides or implements.
    private readonly Dictionary<IMethodSymbol, IMethodSymbol?> AnnotationSignatureTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the method that a method of the compilation overrides or implements, constructed with the type arguments of its type, if their translated parameter
    /// or return types differ in the annotation of the types themselves: the method then gets a dispatcher method with the types of that method.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The overridden or implemented method, or <see langword="null"/> if the types are the same.</returns>
    /// <exception cref="UnsupportedException">The types differ in the annotations of their type arguments or elements, or the method cannot have a dispatcher.</exception>
    private IMethodSymbol? GetAnnotationSignature(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (!AnnotationSignatureTable.TryGetValue(Method, out IMethodSymbol? Signature))
        {
            Signature = FindAnnotationSignature(Method);
            AnnotationSignatureTable[Method] = Signature;
        }

        return Signature;
    }

    private IMethodSymbol? FindAnnotationSignature(IMethodSymbol method)
    {
        if (method.DeclaringSyntaxReferences.IsEmpty || Identifiers.GetFollowedMethods(method, Framework).ToList() is not [IMethodSymbol Implemented])
            return null;

        Location MethodLocation = DeclarationRules.GetLocation(method);
        bool IsDifferent = false;

        for (int i = 0; i < method.Parameters.Length; i++)
            IsDifferent |= IsAnnotationDifferent(method, method.Parameters[i].Type, Implemented.Parameters[i].Type, MethodLocation);

        // A task type is compared through its result type, which is the translated return type.
        if (TypeRules.GetResultType(method) is ITypeSymbol ResultType && TypeRules.GetResultType(Implemented) is ITypeSymbol ImplementedResultType)
            IsDifferent |= IsAnnotationDifferent(method, ResultType, ImplementedResultType, MethodLocation);

        if (!IsDifferent)
            return null;

        // A dispatcher restates neither the contracts of the method, which apply to its own types, nor the values of its out and ref parameters. An init accessor
        // has no method, and a virtual or overriding pure getter has its function in each Dafny class.
        return method.IsAbstract || !IsDispatchedKind(method) || method.Parameters.Any(DeclarationRules.IsReferenceParameter) || HasContractClauses(method)
            ? throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The method {method.ToDisplayString()} differs from {Implemented.ToDisplayString()} in the nullable annotations of its parameters or return value, and is abstract, an init accessor, a virtual or overriding pure getter, or has ref or out parameters or contracts.", MethodLocation)
            : Implemented;
    }

    // An ordinary method, a set accessor, or a get accessor, unless it is a virtual or overriding pure getter.
    private bool IsDispatchedKind(IMethodSymbol method)
        => method.MethodKind == MethodKind.Ordinary ||
           (method.MethodKind == MethodKind.PropertySet && !method.IsInitOnly) ||
           (method.MethodKind == MethodKind.PropertyGet && (!(method.IsVirtual || method.IsOverride) || !Analysis.IsPureGetter(method)));

    /// <summary>
    /// Gets whether a call of a method, or of an accessor, through the type that declares it calls its implementation method: a method with a dispatcher that
    /// has the types of the method it overrides or implements, and that cannot be overridden.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the call calls the implementation method; otherwise, <see langword="false"/>.</returns>
    private bool CallsAnnotationImplementation(IMethodSymbol method)
        => !method.IsVirtual && !method.IsOverride && !method.IsAbstract && GetAnnotationSignature(Members.ResolveMember(method, Location.None)) is not null;

    // Whether the translated types differ, in which case only the annotation of the type itself, and not those of its type arguments or elements, can differ.
    private bool IsAnnotationDifferent(IMethodSymbol method, ITypeSymbol type, ITypeSymbol implementedType, Location location)
        => Conversions.GetDafnyTypeText(type, location) != Conversions.GetDafnyTypeText(implementedType, location) &&
           (Conversions.HasDifferentNestedAnnotations(type, implementedType, location)
                           ? throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The method {method.ToDisplayString()} has the type {type.ToDisplayString()}, which differs from {implementedType.ToDisplayString()} in the method it overrides or implements, in the nullable annotations of its type arguments or elements.", location)
                           : true);

    private bool HasContractClauses(IMethodSymbol method)
    {
        DafnyWriter Clauses = new();

        WriteRequiresClauses(Clauses, method);
        WriteEnsuresClauses(Clauses, method, Analysis.CanThrow(method));
        return !Clauses.IsEmpty;
    }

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
    private void WriteAnnotationDispatcher(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax? syntax, IMethodSymbol signature, string name, string implementationName, Counterpart nameCounterpart, bool isThrowing)
    {
        writer.Write("method", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteMethodTypeParameters(writer, method, syntax?.TypeParameterList, nameCounterpart);
        WriteParameters(writer, method, syntax?.ParameterList, typeSource: signature);
        WriteReturns(writer, TypeRules.GetResultType(signature), [], syntax is null ? nameCounterpart : Counterpart.Of(syntax.ReturnType), syntax?.ReturnType.GetLocation() ?? DeclarationRules.GetLocation(method), isThrowing);
        writer.WriteLine();
        BodyText.WriteFrame(writer, nameCounterpart);
        writer.Write("{", nameCounterpart);
        writer.WriteLine();
        writer.Indent();

        for (int i = 0; i < method.Parameters.Length; i++)
            if (signature.OriginalDefinition.Parameters[i].GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == DisallowNullName))
                WriteLine(writer, $"assume {{:axiom}} {Names.GetParameterName(method.Parameters[i])} != null;", nameCounterpart);

        string TypeArguments = method.TypeParameters.IsEmpty ? string.Empty : $"<{string.Join(", ", method.TypeParameters.Select(p => Names.GetTypeParameterName(p, DeclarationRules.GetLocation(p))))}>";
        string Call = $"{implementationName}{TypeArguments}({string.Join(", ", method.Parameters.Select(Names.GetParameterName))})";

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

        writer.Unindent();
        writer.Write("}", nameCounterpart);
        writer.WriteLine();
    }

    // The dispatcher function of a pure getter whose type differs from that of the getter it overrides or implements: it has the type of that getter, and its
    // body calls the implementation function, which has the type of the property. Dafny checks the conversion of the value.
    private void WriteAnnotationFunctionDispatcher(DafnyWriter writer, PropertyDeclarationSyntax syntax, IMethodSymbol getter, IMethodSymbol signature, string name, string implementationName)
    {
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);

        WriteFunctionHeader(writer, name, signature.ReturnType, syntax, getter, isStateFree: false);
        writer.Write("{", NameCounterpart);
        writer.WriteLine();
        writer.Indent();
        WriteLine(writer, $"{implementationName}()", NameCounterpart);
        writer.Unindent();
        writer.Write("}", NameCounterpart);
        writer.WriteLine();
    }

    private static void WriteLine(DafnyWriter writer, string text, Counterpart counterpart)
    {
        writer.WriteText(text, counterpart);
        writer.WriteLine();
    }
}
