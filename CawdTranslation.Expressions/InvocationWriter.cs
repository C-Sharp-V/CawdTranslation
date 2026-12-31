namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates invocations and object creations (see the Calls and Object Creation sections of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="externals">The external types.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="referenceCalls">Translates calls with reference arguments.</param>
/// <param name="tasks">Translates asynchronous code.</param>
/// <param name="operators">Translates operators and casts.</param>
/// <param name="nullables">Translates nullable values.</param>
/// <param name="frozenCollections">Translates the creation of frozen collections.</param>
/// <param name="argumentLists">Translates the receivers, the type arguments and the arguments of calls.</param>
/// <param name="externalValues">Translates the creations and the constants of the exact rational and integer types.</param>
/// <param name="methodCalls">Translates the calls of methods, local functions, functions and extension members, and the reads of properties.</param>
/// <param name="collections">Translates the creations of collections from collection expressions and LINQ calls.</param>
/// <param name="objectInitializers">Translates the creations with an object or collection initializer.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class InvocationWriter(FrameworkDescription framework, SourceCompilations sources, ExternalTypes externals, DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, DefaultValues defaults, CallParts parts, EqualityWriter equalities, DependencyTracker dependencies, ReferenceArgumentWriter referenceCalls, TaskWriter tasks, OperatorWriter operators, NullableWriter nullables, FrozenCollectionWriter frozenCollections, ArgumentWriter argumentLists, ExternalValueWriter externalValues, MethodCallWriter methodCalls, CollectionWriter collections, InitializerWriter objectInitializers, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes an invocation: a function call, translated in place, a call of a method, or a call with a translation of its own.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The invocation.</param>
    /// <exception cref="UnsupportedException">The invocation is not supported.</exception>
    /// <remarks>
    /// A call of a framework function is translated in place. A call of a method that can throw is hoisted with its exception exit, and another call is
    /// translated in place in a direct position, and hoisted elsewhere.
    /// </remarks>
    public void WriteInvocation(DafnyWriter writer, IInvocationOperation invocation)
    {
        Location CallLocation = invocation.Syntax.GetLocation();

        if (TryWriteSpecialCall(writer, invocation))
            return;

        SupportRules.CheckTypeParameterReceiver(invocation);
        tasks.CheckTaskCall(invocation);

        if (IsUntranslatedRecordMember(invocation.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.RecordGeneratedMemberCall, $"The method {invocation.TargetMethod.ToDisplayString()} is generated for a record, or is its GetHashCode method, and is not translated.", CallLocation);

        if (DeclarationRules.IsExtensionMember(invocation.TargetMethod))
        {
            methodCalls.WriteExtensionCall(writer, invocation);
            return;
        }

        IMethodSymbol Method = members.ResolveMember(invocation.TargetMethod, CallLocation);

        if (members.IsFrameworkFunction(invocation.TargetMethod) || analysis.IsPureMethod(Method))
        {
            hoister.WriteRead(writer, invocation, p => methodCalls.WriteFunctionCall(p, invocation.Instance, invocation.TargetMethod, invocation.Arguments, invocation.Syntax));
            return;
        }

        List<IArgumentOperation> ReferenceArguments = [.. invocation.Arguments.Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out })];

        if (ReferenceArguments.Count > 0)
            referenceCalls.CheckReferenceArguments(ReferenceArguments);

        DafnyWriter Call = new();
        methodCalls.WriteCall(Call, invocation.Instance, invocation.TargetMethod, invocation.Arguments, invocation.Syntax);

        if (ReferenceArguments.Count > 0)
            referenceCalls.WriteReferenceCallResult(writer, invocation, Method, Call, ReferenceArguments);
        else
            methodCalls.WriteMethodCallResult(writer, invocation, Method, Call);
    }

    // The calls of the methods that have their own translation.
    private bool TryWriteSpecialCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        IMethodSymbol Method = invocation.TargetMethod;

        if (MemberRules.IsFunctionInvoke(Method))
            methodCalls.WriteFunctionInvocation(writer, invocation);
        else if (LinqRules.IsFrozenCreation(Method))
            frozenCollections.WriteFrozenCreation(writer, invocation);
        else if (LinqRules.IsLinqMethod(Method))
            collections.WriteLinqCall(writer, invocation);
        else if (MemberRules.IsHasFlag(Method))
            operators.WriteHasFlag(writer, invocation);
        else if (MemberRules.IsEnumIsDefined(Method))
            operators.WriteIsDefined(writer, invocation);
        else if (MemberRules.IsNullableMember(Method))
            nullables.WriteGetValueOrDefault(writer, invocation);
        else if (MemberRules.IsRecordEqualsCall(Method) && invocation.Instance is IOperation Instance)
            WriteRecordEquals(writer, invocation, Instance);
        else
            return false;

        return true;
    }

    // <<left>>.Equals(<<right>>) of a record is a call of its equality function, as ==.
    private void WriteRecordEquals(DafnyWriter writer, IInvocationOperation invocation, IOperation instance)
        => equalities.WriteEquality(writer, invocation.TargetMethod.ContainingType, p => valueWriter.WriteValue(p, instance), p => valueWriter.WriteValue(p, invocation.Arguments[0].Value), Counterpart.Of(invocation.Syntax), invocation.Syntax.GetLocation());

    /// <summary>
    /// Writes the creation of an object.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <exception cref="UnsupportedException">The type, the constructor or an argument is not supported.</exception>
    /// <remarks>
    /// new &lt;&lt;#name&gt;&gt;&lt;&lt;typeArguments&gt;&gt;.&lt;&lt;#constructorName&gt;&gt;(&lt;&lt;arguments&gt;&gt;) for a class, and a call of the static method of the constructor for a structure.
    /// </remarks>
    public void WriteCreation(DafnyWriter writer, IObjectCreationOperation creation)
    {
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : Counterpart.Of(creation.Syntax);

        if (creation.Type is not INamedTypeSymbol CreatedType || creation.Constructor is not IMethodSymbol CreatedConstructor)
            throw new InvalidOperationException($"The creation {creation.Syntax} has no type or no constructor.");

        // A type of another compilation of the list is created with the symbols of its source.
        INamedTypeSymbol Type = sources.ToSourceType(CreatedType);
        IMethodSymbol Constructor = sources.ToSourceSymbol(CreatedConstructor);

        if (externalValues.TryWriteExternalValueCreation(writer, creation, Type, Constructor))
            return;

        CheckDeclaredCreation(Type, Constructor, CreationLocation);

        if (creation.Initializer is IObjectOrCollectionInitializerOperation Initializer)
        {
            objectInitializers.WriteInitializedCreation(writer, creation, Type, Constructor, Initializer);
            return;
        }

        dependencies.RequireType(Type);

        string ConstructorName = names.GetConstructorName(Constructor, CreationLocation);

        if (members.IsFrameworkFunction(Constructor))
        {
            hoister.WriteRead(writer, creation, p => WriteFunctionCreation(p, creation, Type, ConstructorName, TypeCounterpart, CreationLocation));
            return;
        }

        if (Type.TypeKind == TypeKind.Struct && Constructor.IsImplicitlyDeclared)
        {
            defaults.WriteStructureDefault(writer, Type, TypeCounterpart);
            return;
        }

        WriteConstructorCall(writer, creation, Type, ConstructorName, TypeCounterpart, CreationLocation);
    }

    private void CheckDeclaredCreation(INamedTypeSymbol type, IMethodSymbol constructor, Location location)
    {
        if (type.DeclaringSyntaxReferences.IsEmpty)
        {
            if (!framework.TryGetType(type.OriginalDefinition, out _) && !externals.IsExternalType(type.OriginalDefinition))
                throw externals.CreateUnresolvedTypeException(type, location);

            if (!framework.IsDeclaredMethod(constructor.OriginalDefinition) && !members.IsDeclaredExternalMethod(constructor))
                throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The constructor {constructor.ToDisplayString()} has no source, and is not declared in the CAWD framework.", location, constructor);
        }

        // The creation of a structure without a constructor is its default value.
        if (type.TypeKind != TypeKind.Struct || !constructor.IsImplicitlyDeclared)
            members.CheckDeclaredMember(constructor, location);
    }

    // The call of a constructor that is not a framework function, hoisted unless it is in a direct position.
    private void WriteConstructorCall(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, string constructorName, Counterpart typeCounterpart, Location location)
    {
        DafnyWriter Creation = new();

        if (type.TypeKind == TypeKind.Struct)
        {
            parts.WriteStaticPrefix(Creation, type, typeCounterpart, location);
        }
        else
        {
            Creation.Write("new", Counterpart.Of(creation.Syntax));
            Creation.WriteSpace();
            Creation.Write(names.GetTypeName(type, IdentifierKind.Class, location), typeCounterpart);
            types.WriteTypeArguments(Creation, type, typeCounterpart, location);
            Creation.Write(".", typeCounterpart);
        }

        Creation.Write(constructorName, typeCounterpart);
        argumentLists.WriteArguments(Creation, creation.Arguments, typeCounterpart);

        BodyContext Context = hoister.GetCurrentBody(creation);

        Context.Checks?.WriteCallCheck(Counterpart.Of(creation.Syntax));
        Context.Facts?.WriteCallFacts(creation.Constructor ?? throw new InvalidOperationException($"The creation {creation.Syntax} has no constructor."), Creation.Text, Counterpart.Of(creation.Syntax));

        if (Context.DirectOperation == creation)
            writer.Append(Creation);
        else
            writer.Append(hoister.WriteValueTemporary(Context, Creation, type, Counterpart.Of(creation.Syntax), location));
    }

    // The other methods that C# generates for a record, such as ToString, and the GetHashCode method that a record declares, are not translated.
    private static bool IsUntranslatedRecordMember(IMethodSymbol method)
        => method.ContainingType is { IsRecord: true } Record &&
           !Record.DeclaringSyntaxReferences.IsEmpty &&
           method.MethodKind == MethodKind.Ordinary &&
           (method.IsImplicitlyDeclared || (method.Name == nameof(GetHashCode) && method.Parameters.IsEmpty));

    // <<#type>>.<<#constructor>>(<<arguments>>): a constructor that the framework declares as a framework function, such as that of a string, which has no
    // identity that the translated code can observe, is a static function of the trait of the type.
    private void WriteFunctionCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, string constructorName, Counterpart typeCounterpart, Location location)
    {
        parts.WriteStaticPrefix(writer, type, typeCounterpart, location);
        writer.Write(constructorName, typeCounterpart);
        argumentLists.WriteArguments(writer, creation.Arguments, typeCounterpart);
    }
}
