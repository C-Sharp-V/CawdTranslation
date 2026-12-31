namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the calls of methods, local functions, functions and extension members, and the reads of properties (see the Calls section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="referenceCalls">Translates calls with reference arguments.</param>
/// <param name="nullables">Translates nullable values.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="captures">Finds what local functions capture.</param>
/// <param name="fields">Translates the accesses to fields.</param>
/// <param name="annotationSignatures">Finds the methods that have a dispatcher.</param>
/// <param name="argumentLists">Translates the receivers, the type arguments and the arguments of calls.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="resultFacts">Writes what the result of a call says about the function that names it.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class MethodCallWriter(DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, CallParts parts, ReferenceArgumentWriter referenceCalls, NullableWriter nullables, ArrayWriter arrays, LocalFunctionCaptures captures, FieldWriter fields, AnnotationSignatures annotationSignatures, ArgumentWriter argumentLists, MutableInvariantWriter mutableInvariants, CallResultFacts resultFacts, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a call in place: <c>&lt;&lt;receiver&gt;&gt;.&lt;&lt;#name&gt;&gt;&lt;&lt;typeArguments&gt;&gt;(&lt;&lt;arguments&gt;&gt;)</c>, or <c>&lt;&lt;#type&gt;&gt;.&lt;&lt;#name&gt;&gt;</c> for a static method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">The receiver, or <see langword="null"/> for a static method.</param>
    /// <param name="method">The called method.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="syntax">The call in the source.</param>
    /// <param name="receiver">The translated receiver, which replaces <paramref name="instance"/>, such as the temporary variable of a collection initializer.</param>
    public void WriteCall(DafnyWriter writer, IOperation? instance, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, SyntaxNode syntax, DafnyWriter? receiver = null)
        => WriteCall(writer, instance, method, arguments, syntax, receiver, out _);

    /// <summary>
    /// Writes the call of a function in place, after the axiom of the class of the receiver if the function reads the state of its invariants over mutable state.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">The receiver, or <see langword="null"/> for a static method.</param>
    /// <param name="method">The called getter or pure method.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="syntax">The call in the source.</param>
    public void WriteFunctionCall(DafnyWriter writer, IOperation? instance, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, SyntaxNode syntax)
    {
        Counterpart CallCounterpart = Counterpart.Of(syntax);
        INamedTypeSymbol? InvariantType = method.IsStatic ? null : mutableInvariants.FindReadType(method);
        DafnyWriter Call = new();

        WriteCall(Call, instance, method, arguments, syntax, receiver: null, out string ReceiverText);

        bool HasOpening = mutableInvariants.TryWriteOpening(writer, InvariantType, ReceiverText, instance is null or IInstanceReferenceOperation, CallCounterpart);

        writer.Append(Call);

        if (HasOpening)
            writer.Write(")", CallCounterpart);
    }

    private void WriteCall(DafnyWriter writer, IOperation? instance, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, SyntaxNode syntax, DafnyWriter? receiver, out string receiverText)
    {
        receiverText = string.Empty;

        if (method.MethodKind == MethodKind.LocalFunction)
        {
            WriteLocalFunctionCall(writer, method, syntax, arguments);
            return;
        }

        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(syntax);
        Location CallLocation = syntax.GetLocation();
        bool IsBase = false;

        if (receiver is not null)
        {
            writer.Append(receiver);
            writer.Write(".", NameCounterpart);
        }
        else if (method.IsStatic)
        {
            parts.WriteStaticPrefix(writer, method.ContainingType, NameCounterpart, CallLocation);
        }
        else
        {
            parts.CheckExternalReceiver(instance?.Type, method, CallLocation);

            DafnyWriter Prefix = new();

            argumentLists.WriteReceiver(Prefix, instance, method.ContainingType, NameCounterpart, out IsBase);
            writer.Append(Prefix);
            receiverText = MutableInvariantWriter.GetReceiverText(Prefix.Text);
        }

        // A method whose dispatcher has the types of the method it implements is called directly with its own types, unless it can be overridden.
        bool IsImplementation = IsBase
            ? method.IsVirtual || method.IsOverride
            : annotationSignatures.CallsAnnotationImplementation(method);
        string Name = IsImplementation
            ? names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(method.OriginalDefinition), method.Name, CallLocation)
            : names.GetName(IdentifierKind.Method, names.GetMethodSignature(method.OriginalDefinition), method.Name, CallLocation);

        writer.Write(Name, NameCounterpart);
        SupportRules.CheckStringTypeArguments(method.TypeParameters, method.TypeArguments, CallLocation);

        List<NullableForm> FormList = analysis.GetNullableForms(method, CallLocation);

        if (!method.TypeArguments.IsEmpty || FormList.Count > 0)
        {
            writer.Write("<", NameCounterpart);

            for (int i = 0; i < method.TypeArguments.Length; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", NameCounterpart);

                types.WriteType(writer, method.TypeArguments[i], NameCounterpart, CallLocation);
            }

            types.WriteNullableTypeArguments(writer, method, FormList, NameCounterpart, CallLocation);
            writer.Write(">", NameCounterpart);
        }

        argumentLists.WriteArguments(writer, arguments, NameCounterpart);
    }

    /// <summary>
    /// Writes the result of a call of a method that is not a function: in place in a direct position, in a temporary variable elsewhere, or in an <c>Outcome</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <param name="method">The called method.</param>
    /// <param name="callFragment">The translated call.</param>
    /// <exception cref="UnsupportedException">The call is in a place where it cannot be hoisted.</exception>
    public void WriteMethodCallResult(DafnyWriter writer, IOperation call, IMethodSymbol method, DafnyWriter callFragment)
    {
        BodyContext Context = hoister.GetCurrentBody(call);
        Counterpart CallCounterpart = Counterpart.Of(call.Syntax);
        ITypeSymbol? ResultType = TypeRules.GetResultType(method);

        // The call that creates a task is written in place, and its exception is tested when the task is awaited.
        if (Context.DeferredCall == call)
        {
            Context.Checks?.WriteCallCheck(CallCounterpart);
            Context.DeferredMethod = method;
            writer.Append(callFragment);
        }
        else if (analysis.CanThrow(method))
        {
            DafnyWriter Result = parts.WriteThrowingCall(Context, ResultType, callFragment, CallCounterpart);

            resultFacts.WriteFact(Context.Writer, call, method, callFragment.Text, Result.Text, CallCounterpart);
            writer.Append(Result);
        }
        else
        {
            Context.Checks?.WriteCallCheck(CallCounterpart);
            Context.Facts?.WriteCallFacts(method, callFragment.Text, CallCounterpart);

            if (ResultType is not null && resultFacts.HasFact(call, method))
            {
                DafnyWriter Temporary = hoister.WriteValueTemporary(Context, callFragment, ResultType, CallCounterpart, call.Syntax.GetLocation());

                resultFacts.WriteFact(Context.Writer, call, method, callFragment.Text, Temporary.Text, CallCounterpart);
                writer.Append(Temporary);
                return;
            }

            writer.Append(Context.DirectOperation == call || ResultType is null ? callFragment : hoister.WriteValueTemporary(Context, callFragment, ResultType, CallCounterpart, call.Syntax.GetLocation()));
        }
    }

    /// <summary>
    /// Writes a read of a property: a function call for a pure getter or a framework function, and a call of the <c>get</c> accessor otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The read of the property.</param>
    /// <exception cref="UnsupportedException">The property is not supported.</exception>
    public void WritePropertyRead(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Location ReadLocation = property.Syntax.GetLocation();

        if (TaskRules.IsTaskMember(property.Property))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The member {property.Property.ToDisplayString()} of a task type is not supported here.", ReadLocation);

        if (DeclarationRules.IsExtensionMember(property.Property))
        {
            WriteExtensionPropertyRead(writer, property);
            return;
        }

        if (fields.IsStructureLocal(property))
        {
            writer.Write(names.GetFieldName(property.Property.OriginalDefinition), Counterpart.Of(property.Syntax));
            return;
        }

        if (MemberRules.IsArrayMember(property.Property))
        {
            hoister.WriteRead(writer, property, p => arrays.WriteArrayLength(p, property));
            return;
        }

        if (MemberRules.IsNullableMember(property.Property))
        {
            nullables.WriteNullableProperty(writer, property);
            return;
        }

        IMethodSymbol Getter = property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no get accessor.");

        if (property.Property.IsIndexer)
        {
            if (!members.IsFrameworkFunction(Getter))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element access {property.Syntax} is not supported.", ReadLocation);

            hoister.WriteRead(writer, property, p => WriteCall(p, property.Instance, Getter, property.Arguments, property.Syntax));
            return;
        }

        IMethodSymbol Resolved = members.ResolveMember(Getter, ReadLocation);

        if (analysis.IsPureGetterRead(Getter))
        {
            hoister.WriteRead(writer, property, p => WriteFunctionCall(p, property.Instance, Getter, [], property.Syntax));
            return;
        }

        DafnyWriter Call = new();
        WriteCall(Call, property.Instance, Getter, [], property.Syntax);
        WriteMethodCallResult(writer, property, Resolved, Call);
    }

    /// <summary>
    /// Writes the invocation of a <c>Func</c> value, <c>&lt;&lt;function&gt;&gt;(&lt;&lt;arguments&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The invocation.</param>
    /// <exception cref="UnsupportedException">The function or an argument is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;function&gt;&gt;(&lt;&lt;arguments&gt;&gt;), for f(x) and f.Invoke(x) on a Func value. An invocation has no effect, and is translated in place.
    /// </remarks>
    public void WriteFunctionInvocation(DafnyWriter writer, IInvocationOperation invocation)
    {
        IOperation Function = invocation.Instance ?? throw new InvalidOperationException($"The invocation {invocation.Syntax} has no function.");
        Counterpart ArgumentCounterpart = invocation.Syntax is InvocationExpressionSyntax Syntax ? Counterpart.Of(Syntax.ArgumentList) : Counterpart.Of(invocation.Syntax);

        valueWriter.WriteValue(writer, Function);
        argumentLists.WriteArguments(writer, invocation.Arguments, ArgumentCounterpart);
    }

    /// <summary>
    /// Writes a call of an extension method: a call of its implementation method, with the receiver as the first argument of an instance member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The receiver or an argument is not supported.</exception>
    /// <remarks>
    /// A call of an extension method: &lt;&lt;#class&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;receiver&gt;&gt;, &lt;&lt;arguments&gt;&gt;), with the implementation method, and the receiver as the first argument of
    /// an instance member.
    /// </remarks>
    public void WriteExtensionCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        Location CallLocation = invocation.Syntax.GetLocation();
        List<IArgumentOperation> ReferenceArguments = [.. invocation.Arguments.Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out })];

        if (ReferenceArguments.Count > 0)
            referenceCalls.CheckReferenceArguments(ReferenceArguments);

        DafnyWriter Call = new();

        WriteExtensionAccessorName(Call, invocation.TargetMethod, CounterpartRules.GetCallNameCounterpart(invocation.Syntax), CallLocation);
        argumentLists.WriteArguments(Call, invocation.Arguments, CounterpartRules.GetCallNameCounterpart(invocation.Syntax), leadingValue: invocation.Instance, leadingParameter: invocation.TargetMethod.ContainingType.ExtensionParameter);

        if (analysis.IsPureMethod(invocation.TargetMethod))
        {
            hoister.WriteRead(writer, invocation, p => p.Append(Call));
            return;
        }

        if (ReferenceArguments.Count > 0)
            referenceCalls.WriteReferenceCallResult(writer, invocation, invocation.TargetMethod, Call, ReferenceArguments);
        else
            WriteMethodCallResult(writer, invocation, invocation.TargetMethod, Call);
    }

    /// <summary>
    /// Writes the name of the implementation method of an extension member, with the type arguments of the block followed by those of the member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteExtensionAccessorName(DafnyWriter writer, IMethodSymbol member, Counterpart counterpart, Location location)
    {
        // A generated or unverified member may not be declared.
        _ = members.ResolveMember(member, location);

        IMethodSymbol Implementation = DeclarationRules.GetExtensionImplementation(member);
        List<ITypeSymbol> TypeArgumentList = [.. member.ContainingType.TypeArguments, .. member.TypeArguments];

        SupportRules.CheckStringTypeArguments(member.ContainingType.TypeParameters, member.ContainingType.TypeArguments, location);
        SupportRules.CheckStringTypeArguments(member.TypeParameters, member.TypeArguments, location);

        parts.WriteStaticPrefix(writer, Implementation.ContainingType, counterpart, location);
        writer.Write(names.GetStaticMethodName(Implementation, member.Name, location), counterpart);

        if (TypeArgumentList.Count == 0)
            return;

        writer.Write("<", counterpart);

        for (int i = 0; i < TypeArgumentList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            types.WriteType(writer, TypeArgumentList[i], counterpart, location);
        }

        writer.Write(">", counterpart);
    }

    // A read of an extension property: a call of the implementation function of a pure getter, translated in place, or of its implementation method.
    private void WriteExtensionPropertyRead(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        IMethodSymbol Getter = property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no get accessor.");
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);
        Location ReadLocation = property.Syntax.GetLocation();
        DafnyWriter Call = new();

        WriteExtensionAccessorName(Call, Getter, NameCounterpart, ReadLocation);
        argumentLists.WriteArguments(Call, [], NameCounterpart, leadingValue: property.Instance, leadingParameter: property.Property.ContainingType.ExtensionParameter);

        if (analysis.IsPureGetterRead(Getter))
            hoister.WriteRead(writer, property, p => p.Append(Call));
        else
            WriteMethodCallResult(writer, property, Getter, Call);
    }

    // A call of a local function: <<#type>>.<<#name>> for a static one, with the type parameters of the containing method and of the local functions that contain it,
    // followed by its own type arguments, and the captured variables after the arguments.
    private void WriteLocalFunctionCall(DafnyWriter writer, IMethodSymbol localFunction, SyntaxNode syntax, System.Collections.Immutable.ImmutableArray<IArgumentOperation> arguments)
    {
        IMethodSymbol LocalFunction = localFunction.OriginalDefinition;
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(syntax);
        Location CallLocation = syntax.GetLocation();

        if (captures.IsStaticLocalFunction(LocalFunction))
            parts.WriteStaticPrefix(writer, LocalFunction.ContainingType, NameCounterpart, CallLocation);

        writer.Write(names.GetLocalFunctionName(LocalFunction), NameCounterpart);

        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<ITypeParameterSymbol> EnclosingList = [.. TypeParameterList.Take(TypeParameterList.Count - LocalFunction.TypeParameters.Length)];

        SupportRules.CheckStringTypeArguments(localFunction.TypeParameters, localFunction.TypeArguments, CallLocation);

        if (EnclosingList.Count > 0 || !localFunction.TypeArguments.IsEmpty)
        {
            writer.Write("<", NameCounterpart);
            writer.WriteText(string.Join(", ", EnclosingList.Select(p => names.GetTypeParameterName(p, CallLocation))), NameCounterpart);

            for (int i = 0; i < localFunction.TypeArguments.Length; i++)
            {
                if (i > 0 || EnclosingList.Count > 0)
                    writer.WriteText(", ", NameCounterpart);

                types.WriteType(writer, localFunction.TypeArguments[i], NameCounterpart, CallLocation);
            }

            writer.Write(">", NameCounterpart);
        }

        argumentLists.WriteArguments(writer, arguments, NameCounterpart, extraNames: [.. captures.GetCapturedVariables(LocalFunction).Select(names.GetVariableName)]);
    }
}
