namespace CSharpV.Cawd.Translation.Expressions;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes the parts that the calls of methods, functions and constructors have in common (see the Calls and Creations section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="types">Writes the types.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
internal sealed class CallParts(FrameworkDescription framework, DafnyNames names, MemberResolver members, TypeWriter types, DependencyTracker dependencies)
{
    /// <summary>
    /// Writes what precedes the name of a static member, <c>&lt;&lt;#type&gt;&gt;&lt;&lt;classTypeArguments&gt;&gt;.</c>, with the trait of a class, the datatype of a structure, an interface, or the fixed name of an integer type or of <see langword="char"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type that declares the member.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteStaticPrefix(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        // The static members of an integer type or of char are declared in its newtype, which has a fixed name, and those of float and double in FloatValue.
        if (TypeRules.SpecialTypeNameTable.TryGetValue(type.SpecialType, out string? SpecialName) || TypeRules.IsFloatType(type))
        {
            writer.Write(SpecialName ?? TypeRules.FloatValueName, counterpart);
            writer.Write(".", counterpart);
            return;
        }

        if (TryWriteExternalValueStaticPrefix(writer, type, counterpart, location))
            return;

        IdentifierKind Kind = type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype :
                              type.TypeKind == TypeKind.Interface ? IdentifierKind.Interface :
                              IdentifierKind.Trait;

        dependencies.RequireType(type);
        writer.Write(names.GetTypeName(type, Kind, location), counterpart);
        types.WriteTypeArguments(writer, type, counterpart, location);
        writer.Write(".", counterpart);
    }

    /// <summary>
    /// Writes the call of a static function of a class or a structure, <c>&lt;&lt;#type&gt;&gt;&lt;&lt;typeArguments&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;argument1&gt;&gt;, ..., &lt;&lt;argumentN&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type that declares the function, or an external value type.</param>
    /// <param name="function">The function.</param>
    /// <param name="arguments">Writes each argument.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteStaticFunctionCall(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol function, Action<DafnyWriter>[] arguments, Counterpart counterpart, Location location)
    {
        if (!TryWriteExternalValueStaticPrefix(writer, type, counterpart, location))
        {
            dependencies.RequireType(type);
            writer.Write(names.GetTypeName(type, type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype : IdentifierKind.Trait, location), counterpart);
            types.WriteTypeArguments(writer, type, counterpart, location);
            writer.Write(".", counterpart);
        }

        writer.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(function), function.Name, location), counterpart);
        writer.Write("(", counterpart);

        for (int i = 0; i < arguments.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            arguments[i](writer);
        }

        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes <c>var &lt;&lt;temporary&gt;&gt;: Outcome&lt;&lt;&lt;type&gt;&gt;&gt; := &lt;&lt;call&gt;&gt;;</c> followed by the test of a thrown exception and its exception exit.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="returnType">The return type of the method, or <see langword="null"/> if it doesn't return a value.</param>
    /// <param name="call">The translated call.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <returns>A fragment with <c>&lt;&lt;temporary&gt;&gt;.value</c>, or an empty fragment if the method doesn't return a value.</returns>
    public DafnyWriter WriteThrowingCall(BodyContext context, ITypeSymbol? returnType, DafnyWriter call, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        string Temporary = context.CreateTemporary();

        context.Checks?.WriteCallCheck(counterpart);
        BodyText.WriteTemporary(context, Temporary, p => WriteOutcomeOf(p, returnType, counterpart), call, counterpart);
        Main.WriteText($"if {Temporary}.Thrown?", counterpart);
        Main.WriteLine();
        Main.Write("{", counterpart);
        Main.WriteLine();
        Main.Indent();
        BodyText.WriteExceptionExit(context, $"{Temporary}.exception", counterpart);
        Main.Unindent();
        Main.Write("}", counterpart);
        Main.WriteLine();

        DafnyWriter Fragment = new();

        if (returnType is not null)
            Fragment.WriteText($"{Temporary}.value", counterpart);

        return Fragment;
    }

    /// <summary>
    /// Writes the type of the result of a method that can throw, <c>Outcome&lt;&lt;&lt;type&gt;&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="returnType">The return type of the method, or <see langword="null"/> if it doesn't return a value.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <exception cref="UnsupportedException">The return type is not supported.</exception>
    public void WriteOutcomeOf(DafnyWriter writer, ITypeSymbol? returnType, Counterpart counterpart)
    {
        writer.WriteText("Outcome<", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            types.WriteType(writer, returnType, counterpart, Location.None);

        writer.Write(">", counterpart);
    }

    /// <summary>
    /// Checks that the Dafny type of the receiver of a member declared by an external type has this member.
    /// </summary>
    /// <param name="receiverType">The type of the receiver.</param>
    /// <param name="method">The member.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The receiver is of a type declared in the framework, which doesn't follow the external type.</exception>
    /// <remarks>
    /// An instance member declared by an external type is a member of the Dafny type of the receiver only if the external type is a base that the receiver's
    /// type follows: a type declared in the framework only extends the bases that the manifest declares for it.
    /// </remarks>
    public void CheckExternalReceiver(ITypeSymbol? receiverType, IMethodSymbol method, Location location)
    {
        INamedTypeSymbol DeclaringType = method.ContainingType;

        if (method.IsStatic ||
            receiverType is not INamedTypeSymbol Receiver ||
            SymbolEqualityComparer.Default.Equals(Receiver.OriginalDefinition, DeclaringType.OriginalDefinition) ||
            !method.DeclaringSyntaxReferences.IsEmpty ||
            framework.IsDeclaredMethod(method.OriginalDefinition) ||
            !members.IsDeclaredExternalMethod(method) ||
            framework.IsFollowed(Receiver, DeclaringType))
        {
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} of the external type {DeclaringType.ToDisplayString()} is used through {Receiver.ToDisplayString()}, which doesn't derive from it in the CAWD framework.", location);
    }

    // rational. or integer., the newtype that declares the static members of the type.
    private bool TryWriteExternalValueStaticPrefix(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (!TypeRules.IsExternalValueType(type))
            return false;

        writer.Write(types.GetExternalValueTypeName(type, location), counterpart);
        writer.Write(".", counterpart);
        return true;
    }
}
