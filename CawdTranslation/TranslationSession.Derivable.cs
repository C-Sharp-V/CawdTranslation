namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

/// <content>
/// Translates the redeclarations of the framework methods and functions that a class derived from a derivable class of the framework inherits without body (see
/// the Exception Classes section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The subset type of the sequences of elements of a derivable collection, declared by the framework.
    private const string BoundedSequenceName = "BoundedSeq";

    // A name in the text of a Dafny clause: an identifier not preceded by a character of an identifier, a question mark, or a dot that is not part of the
    // .. operator of a slice, since a name after a single dot is a member.
    private static readonly Regex ClauseNameRegex = new(@"(?<![A-Za-z0-9_'?])(?<!(?<!\.)\.)[A-Za-z_][A-Za-z0-9_']*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Writes, in the Dafny class of a class that is not abstract and that derives from a class declared in the framework, the redeclaration without body of each
    /// instance method and function of the framework that its trait inherits without body, and that no class of the compilation in its chain of base classes
    /// overrides (see the Exception Classes section of the specification).
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="counterpart">The counterpart of the tokens, the name of the class.</param>
    /// <param name="isFirst">Whether no member has been written yet, updated when a member is written.</param>
    private void WriteFrameworkRedeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, ref bool isFirst)
    {
        if (type.IsAbstract)
            return;

        HashSet<ISymbol> OverriddenSet = new(SymbolEqualityComparer.Default);
        INamedTypeSymbol? FrameworkBase = type;

        for (; FrameworkBase is not null && !FrameworkBase.DeclaringSyntaxReferences.IsEmpty; FrameworkBase = FrameworkBase.BaseType)
            foreach (IMethodSymbol Method in FrameworkBase.GetMembers().OfType<IMethodSymbol>())
                for (IMethodSymbol? Overridden = Method.OverriddenMethod; Overridden is not null; Overridden = Overridden.OverriddenMethod)
                    _ = OverriddenSet.Add(Overridden.OriginalDefinition);

        if (FrameworkBase is not null)
        {
            WriteInheritedFrameworkMembers(writer, FrameworkBase, OverriddenSet, counterpart, ref isFirst);
            WriteBaseConstructorRedeclarations(writer, type, counterpart, ref isFirst);
        }
    }

    /// <summary>
    /// Writes the redeclarations without body, with the <c>{:axiom}</c> attribute, of the instance methods and functions without body of a class declared in the
    /// framework and of its base classes, except those in a set of overridden methods: the methods of the framework, the <c>Elements</c> function of a collection,
    /// with the <see cref="BoundedSequenceName"/> type of its elements, and the framework functions without body, with the <c>reads this</c> clause unless they
    /// read no mutable state, each with the clauses of its Dafny model that the framework manifest lists. The framework builder uses the same redeclarations to check the Dafny models of derivable classes.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="frameworkBase">The class declared in the framework, constructed with the type arguments of the derived class.</param>
    /// <param name="overriddenSet">The methods that a class of the compilation overrides, which are not redeclared.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="isFirst">Whether no member has been written yet, updated when a member is written.</param>
    public void WriteInheritedFrameworkMembers(DafnyWriter writer, INamedTypeSymbol frameworkBase, HashSet<ISymbol> overriddenSet, Counterpart counterpart, ref bool isFirst)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(frameworkBase);
        ArgumentNullException.ThrowIfNull(overriddenSet);

        HashSet<string> WrittenSet = new(StringComparer.Ordinal);

        // The trait of a class that derives only from System.Object extends the Dafny object type, rather than the trait of System.Object.
        for (INamedTypeSymbol? Base = frameworkBase; Base is not null && Base.SpecialType != SpecialType.System_Object && Framework.TryGetType(Base.OriginalDefinition, out ManifestType? DeclaredType); Base = Base.BaseType)
        {
            if (DeclaredType.IsCollection && WrittenSet.Add(SequenceWriter.ElementsName))
                WriteElementsRedeclaration(writer, Base, DeclaredType, counterpart, ref isFirst);

            foreach (IMethodSymbol Method in Base.GetMembers().OfType<IMethodSymbol>().Where(p => !overriddenSet.Contains(p.OriginalDefinition)))
            {
                ManifestFunction? Function = null;
                bool IsMethod = IsRedeclared(Method);
                bool IsFunction = !IsMethod && IsRedeclaredFunction(Method, out Function);

                if (!IsMethod && !IsFunction)
                    continue;

                string Name = Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(Method.OriginalDefinition)), Method.Name, Location.None);

                if (!WrittenSet.Add(Name))
                    continue;

                BodyText.WriteSeparator(writer, ref isFirst);

                if (IsFunction)
                    WriteFunctionRedeclaration(writer, Method, Name, Function?.ReadsNoState ?? false, counterpart);
                else
                    WriteMethodRedeclaration(writer, Method, Name, counterpart);

                WriteMemberClauses(writer, Method, Base, counterpart);
            }
        }
    }

    // A public instance method or accessor that the framework declares as a method.
    private bool IsRedeclared(IMethodSymbol method)
        => !method.IsStatic &&
           method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet &&
           Framework.IsDeclaredMethod(method.OriginalDefinition) &&
           !Framework.IsFunction(method.OriginalDefinition, out _);

    // An instance framework function without body in its Dafny model.
    private bool IsRedeclaredFunction(IMethodSymbol method, out ManifestFunction? function)
        => Framework.TryGetFunction(method.OriginalDefinition, out function) && !method.IsStatic && !function.HasBody;

    // function {:axiom} Elements(): BoundedSeq<<<elementType>>>, with reads this unless the function reads no mutable state.
    private void WriteElementsRedeclaration(DafnyWriter writer, INamedTypeSymbol collection, ManifestType declaredType, Counterpart counterpart, ref bool isFirst)
    {
        ITypeSymbol ElementType = TypeRules.GetEnumerableElementType(collection) ?? throw new InvalidOperationException($"The collection {collection.ToDisplayString()} has no element type.");

        BodyText.WriteSeparator(writer, ref isFirst);
        writer.WriteText($"function {{:axiom}} {SequenceWriter.ElementsName}(): {BoundedSequenceName}<", counterpart);
        Types.WriteType(writer, ElementType, counterpart, Location.None);
        writer.Write(">", counterpart);
        writer.WriteLine();
        WriteReadsThis(writer, declaredType.ElementsReadsNoState, counterpart);
    }

    // method {:axiom} <<#name>><<typeParameters>>(<<parameters>>) returns (<<returnValues>>), with the frame clause of all methods.
    private void WriteMethodRedeclaration(DafnyWriter writer, IMethodSymbol method, string name, Counterpart counterpart)
    {
        writer.WriteText("method {:axiom} ", counterpart);
        writer.Write(name, counterpart);
        WriteMethodTypeParameters(writer, method, syntax: null, counterpart);
        Types.WithNullableFormContext(method, p =>
        {
            ParameterLists.WriteParameters(writer, p, syntax: null);
            WriteReturns(writer, TypeRules.GetResultType(p), DeclarationRules.GetReferenceParameters(p), counterpart, Location.None, Catalog.FrameworkMethodCanThrow(method));
        });
        writer.WriteLine();
        BodyText.WriteFrame(writer, counterpart);
    }

    // function {:axiom} <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>, with reads this unless the function reads no mutable state.
    private void WriteFunctionRedeclaration(DafnyWriter writer, IMethodSymbol method, string name, bool readsNoState, Counterpart counterpart)
    {
        writer.WriteText("function {:axiom} ", counterpart);
        writer.Write(name, counterpart);
        WriteMethodTypeParameters(writer, method, syntax: null, counterpart);
        Types.WithNullableFormContext(method, p =>
        {
            ParameterLists.WriteParameters(writer, p, syntax: null);
            writer.WriteText(": ", counterpart);
            Types.WriteType(writer, p.ReturnType, counterpart, Location.None);
        });
        writer.WriteLine();
        WriteReadsThis(writer, readsNoState, counterpart);
    }

    private static void WriteReadsThis(DafnyWriter writer, bool readsNoState, Counterpart counterpart)
    {
        if (readsNoState)
            return;

        writer.Indent();
        writer.WriteText("reads this", counterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    // The clauses of the member in the Dafny model of its class, listed by the framework manifest, with each name of a type parameter of the class replaced with
    // its type argument.
    private void WriteMemberClauses(DafnyWriter writer, IMethodSymbol method, INamedTypeSymbol frameworkClass, Counterpart counterpart)
    {
        ImmutableArray<string> Clauses = Framework.GetMemberClauses(method);

        if (Clauses.IsEmpty)
            return;

        Dictionary<string, string> ArgumentTable = GetTypeArgumentTable(frameworkClass, counterpart);

        writer.Indent();

        foreach (string Clause in Clauses)
        {
            writer.WriteText(ReplaceNames(Clause, ArgumentTable), counterpart);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    /// <summary>
    /// Replaces names in the text of a Dafny clause, in a single pass. A name is an identifier that is not preceded by a letter, a digit, <c>_</c>, <c>'</c>,
    /// <c>?</c>, or a <c>.</c> that is not part of the <c>..</c> operator of a slice.
    /// </summary>
    /// <param name="clause">The text of the clause.</param>
    /// <param name="nameTable">The replacement of each name to replace.</param>
    /// <returns>The clause, with each name of the table replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="clause"/> or <paramref name="nameTable"/> is <see langword="null"/>.</exception>
    public static string ReplaceNames(string clause, IReadOnlyDictionary<string, string> nameTable)
    {
        ArgumentNullException.ThrowIfNull(clause);
        ArgumentNullException.ThrowIfNull(nameTable);

        return ClauseNameRegex.Replace(clause, p => nameTable.TryGetValue(p.Value, out string? Replacement) ? Replacement : p.Value);
    }

    // The translated type argument of each type parameter of a constructed class, including those of its containing types, by the name of the type parameter.
    private Dictionary<string, string> GetTypeArgumentTable(INamedTypeSymbol constructedClass, Counterpart counterpart)
    {
        List<ITypeParameterSymbol> ParameterList = TypeRules.GetAllTypeParameters(constructedClass.OriginalDefinition);
        List<ITypeSymbol> ArgumentList = TypeRules.GetAllTypeArguments(constructedClass);
        Dictionary<string, string> ArgumentTable = new(StringComparer.Ordinal);

        for (int i = 0; i < ParameterList.Count; i++)
        {
            DafnyWriter ArgumentWriter = new();

            Types.WriteType(ArgumentWriter, ArgumentList[i], counterpart, Location.None);
            ArgumentTable[Names.GetTypeParameterName(ParameterList[i], Location.None)] = ArgumentWriter.Text;
        }

        return ArgumentTable;
    }
}
