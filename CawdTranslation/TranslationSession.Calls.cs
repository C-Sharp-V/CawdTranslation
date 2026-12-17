namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates calls, creations and property reads (see the Calls and Creations, Call Hoisting, Calls of Throwing Methods and Property Access sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether a method is a framework function: a method without source that the framework manifest lists as a Dafny function.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is a framework function; otherwise, <see langword="false"/>.</returns>
    public bool IsFrameworkFunction(IMethodSymbol method)
        => method.DeclaringSyntaxReferences.IsEmpty && framework.IsFunction(method.OriginalDefinition, out _);

    // A pure getter, or the getter of an external type, which is declared as a function: its read is a call translated in place.
    private bool IsPureGetterRead(IMethodSymbol getter)
        => ResolveMember(getter, Location.None).OriginalDefinition is IMethodSymbol Resolved && (IsPureGetter(Resolved) || IsExternalGetter(Resolved));

    // The method of a call, resolved as specified in the Referenced Assemblies section, after the check of its receiver.
    private IMethodSymbol ResolveCalled(IInvocationOperation invocation)
    {
        CheckTypeParameterReceiver(invocation);
        return ResolveMember(invocation.TargetMethod, invocation.Syntax.GetLocation());
    }

    // A method called on a value of a type parameter through a type that is not one of its bounds, such as a method of object, has no declaration that the
    // translated code can call.
    private static void CheckTypeParameterReceiver(IInvocationOperation invocation)
    {
        if (invocation.Instance?.Type is ITypeParameterSymbol TypeParameter && !TypeParameter.ConstraintTypes.Any(p => p.OriginalDefinition.Equals(invocation.TargetMethod.ContainingType.OriginalDefinition, SymbolEqualityComparer.Default)))
            throw UnsupportedException.Create(UnsupportedCode.TypeParameterReceiver, $"The method {invocation.TargetMethod.ToDisplayString()} is called on a value of the type parameter {TypeParameter.Name}, through a type that is not one of its bounds.", invocation.Syntax.GetLocation());
    }

    // Equals(<<record>>) of a record of the compilation, generated or declared, is translated as its equality function.
    private static bool IsRecordEqualsCall(IMethodSymbol method)
        => method.ContainingType is { IsRecord: true } Record &&
           !Record.DeclaringSyntaxReferences.IsEmpty &&
           method.Name == nameof(Equals) &&
           method.Parameters.Length == 1 &&
           method.Parameters[0].Type.Equals(Record, SymbolEqualityComparer.Default);

    // The other methods that C# generates for a record, such as ToString, and the GetHashCode method that a record declares, are not translated.
    private static bool IsUntranslatedRecordMember(IMethodSymbol method)
        => method.ContainingType is { IsRecord: true } Record &&
           !Record.DeclaringSyntaxReferences.IsEmpty &&
           method.MethodKind == MethodKind.Ordinary &&
           (method.IsImplicitlyDeclared || (method.Name == nameof(GetHashCode) && method.Parameters.IsEmpty));

    // A member without source is the member of another compilation of the list, or a member declared in the framework.
    private IMethodSymbol ResolveMember(IMethodSymbol method, Location location)
    {
        IMethodSymbol Resolved = ResolveMemberSource(method, location);

        CheckDeclaredGeneratedMember(Resolved, location);
        return Resolved;
    }

    private IMethodSymbol ResolveMemberSource(IMethodSymbol method, Location location)
        => IsExternalExtensionMember(method, out IMethodSymbol? Implementation)
            ? ResolveExternalExtensionMember(method, Implementation, location)
            : ResolveOtherMemberSource(method, location);

    private IMethodSymbol ResolveOtherMemberSource(IMethodSymbol method, Location location)
        => IsOwnSource(method) || framework.IsDeclaredMethod(method.OriginalDefinition) || IsDeclaredExternalMethod(method)
            ? method
            : TryResolveInCompilations(method.ContainingType, out INamedTypeSymbol? SourceType) &&
              SourceType.GetMembers(method.Name).OfType<IMethodSymbol>().FirstOrDefault(p => Identifiers.GetMemberId(p) == Identifiers.GetMemberId(method.OriginalDefinition)) is IMethodSymbol Source
                ? Source
                : IsArrayMember(method)
                    ? throw UnsupportedException.Create(UnsupportedCode.UnsupportedArrayMember, $"The member {method.Name} of an array is not supported.", location)
                    : IsExternalValueMember(method)
                        ? throw CreateExternalValueMemberException(method, location)
                        : throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} has no source, and is not declared in the CAWD framework.", location, method);

    // A call of a framework function is translated in place. A call of a method that can throw is hoisted with its exception exit, and another call is
    // translated in place in a direct position, and hoisted elsewhere.
    private void WriteInvocation(DafnyWriter writer, IInvocationOperation invocation)
    {
        Location CallLocation = invocation.Syntax.GetLocation();

        if (IsFunctionInvoke(invocation.TargetMethod))
        {
            WriteFunctionInvocation(writer, invocation);
            return;
        }

        if (IsFrozenCreation(invocation.TargetMethod))
        {
            WriteFrozenCreation(writer, invocation);
            return;
        }

        if (IsLinqMethod(invocation.TargetMethod))
        {
            WriteLinqCall(writer, invocation);
            return;
        }

        if (IsHasFlag(invocation.TargetMethod))
        {
            WriteHasFlag(writer, invocation);
            return;
        }

        if (IsEnumIsDefined(invocation.TargetMethod))
        {
            WriteIsDefined(writer, invocation);
            return;
        }

        if (IsNullableMember(invocation.TargetMethod))
        {
            WriteGetValueOrDefault(writer, invocation);
            return;
        }

        // <<left>>.Equals(<<right>>) of a record is a call of its equality function, as ==.
        if (IsRecordEqualsCall(invocation.TargetMethod) && invocation.Instance is IOperation Instance)
        {
            WriteEquality(writer, invocation.TargetMethod.ContainingType, p => WriteValue(p, Instance), p => WriteValue(p, invocation.Arguments[0].Value), Counterpart.Of(invocation.Syntax), CallLocation);
            return;
        }

        CheckTypeParameterReceiver(invocation);
        CheckTaskCall(invocation);

        if (IsUntranslatedRecordMember(invocation.TargetMethod))
            throw UnsupportedException.Create(UnsupportedCode.RecordGeneratedMemberCall, $"The method {invocation.TargetMethod.ToDisplayString()} is generated for a record, or is its GetHashCode method, and is not translated.", CallLocation);

        if (DeclarationRules.IsExtensionMember(invocation.TargetMethod))
        {
            WriteExtensionCall(writer, invocation);
            return;
        }

        IMethodSymbol Method = ResolveMember(invocation.TargetMethod, CallLocation);

        if (IsFrameworkFunction(invocation.TargetMethod) || IsPureMethod(Method))
        {
            WriteRead(writer, invocation, p => WriteCall(p, invocation.Instance, invocation.TargetMethod, invocation.Arguments, invocation.Syntax));
            return;
        }

        List<IArgumentOperation> ReferenceArguments = [.. invocation.Arguments.Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.Ref or RefKind.Out })];

        if (ReferenceArguments.Count > 0)
            CheckReferenceArguments(ReferenceArguments);

        DafnyWriter Call = new();
        WriteCall(Call, invocation.Instance, invocation.TargetMethod, invocation.Arguments, invocation.Syntax);

        if (ReferenceArguments.Count > 0)
            WriteReferenceCallResult(writer, invocation, Method, Call, ReferenceArguments);
        else
            WriteMethodCallResult(writer, invocation, Method, Call);
    }

    // The result of a call of a method that is not a function: in place in a direct position, in a temporary variable elsewhere, or in an Outcome.
    private void WriteMethodCallResult(DafnyWriter writer, IOperation call, IMethodSymbol method, DafnyWriter callFragment)
    {
        BodyContext Context = GetCurrentBody(call);
        Counterpart CallCounterpart = Counterpart.Of(call.Syntax);
        ITypeSymbol? ResultType = TypeRules.GetResultType(method);

        // The call that creates a task is written in place, and its exception is tested when the task is awaited.
        if (Context.DeferredCall == call)
        {
            Context.DeferredMethod = method;
            writer.Append(callFragment);
        }
        else if (CanThrow(method))
        {
            writer.Append(WriteThrowingCall(Context, ResultType, callFragment, CallCounterpart));
        }
        else if (Context.DirectOperation == call || ResultType is null)
        {
            writer.Append(callFragment);
        }
        else
        {
            writer.Append(WriteValueTemporary(Context, callFragment, ResultType, CallCounterpart, call.Syntax.GetLocation()));
        }
    }

    /// <summary>
    /// Writes <c>var &lt;&lt;temporary&gt;&gt;: Outcome&lt;&lt;&lt;type&gt;&gt;&gt; := &lt;&lt;call&gt;&gt;;</c> followed by the test of a thrown exception and its exception exit.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="returnType">The return type of the method, or <see langword="null"/> if it doesn't return a value.</param>
    /// <param name="call">The translated call.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <returns>A fragment with <c>&lt;&lt;temporary&gt;&gt;.value</c>, or an empty fragment if the method doesn't return a value.</returns>
    private DafnyWriter WriteThrowingCall(BodyContext context, ITypeSymbol? returnType, DafnyWriter call, Counterpart counterpart)
    {
        DafnyWriter Main = context.Writer;
        string Temporary = context.CreateTemporary();

        WriteTemporary(context, Temporary, p => WriteOutcomeOf(p, returnType, counterpart), call, counterpart);
        Main.WriteText($"if {Temporary}.Thrown?", counterpart);
        Main.WriteLine();
        Main.Write("{", counterpart);
        Main.WriteLine();
        Main.Indent();
        WriteExceptionExit(context, $"{Temporary}.exception", counterpart);
        Main.Unindent();
        Main.Write("}", counterpart);
        Main.WriteLine();

        DafnyWriter Fragment = new();

        if (returnType is not null)
            Fragment.WriteText($"{Temporary}.value", counterpart);

        return Fragment;
    }

    private void WriteOutcomeOf(DafnyWriter writer, ITypeSymbol? returnType, Counterpart counterpart)
    {
        writer.WriteText("Outcome<", counterpart);

        if (returnType is null)
            writer.WriteText("()", counterpart);
        else
            WriteType(writer, returnType, counterpart, Location.None);

        writer.Write(">", counterpart);
    }

    /// <summary>
    /// Writes a call in place: <c>&lt;&lt;receiver&gt;&gt;.&lt;&lt;#name&gt;&gt;&lt;&lt;typeArguments&gt;&gt;(&lt;&lt;arguments&gt;&gt;)</c>, or <c>&lt;&lt;#type&gt;&gt;.&lt;&lt;#name&gt;&gt;</c> for a static method.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">The receiver, or <see langword="null"/> for a static method.</param>
    /// <param name="method">The called method.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="syntax">The call in the source.</param>
    /// <param name="receiver">The translated receiver, which replaces <paramref name="instance"/>, such as the temporary variable of a collection initializer.</param>
    private void WriteCall(DafnyWriter writer, IOperation? instance, IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments, SyntaxNode syntax, DafnyWriter? receiver = null)
    {
        if (method.MethodKind == MethodKind.LocalFunction)
        {
            WriteLocalFunctionCall(writer, method, syntax, arguments);
            return;
        }

        Counterpart NameCounterpart = GetCallNameCounterpart(syntax);
        Location CallLocation = syntax.GetLocation();
        bool IsBase = false;

        if (receiver is not null)
        {
            writer.Append(receiver);
            writer.Write(".", NameCounterpart);
        }
        else if (method.IsStatic)
        {
            WriteStaticPrefix(writer, method.ContainingType, NameCounterpart, CallLocation);
        }
        else
        {
            CheckExternalReceiver(instance?.Type, method, CallLocation);
            WriteReceiver(writer, instance, method.ContainingType, NameCounterpart, out IsBase);
        }

        // A method whose dispatcher has the types of the method it implements is called directly with its own types, unless it can be overridden.
        bool IsImplementation = IsBase
            ? method.IsVirtual || method.IsOverride
            : CallsAnnotationImplementation(method);
        string Name = IsImplementation
            ? GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(method.OriginalDefinition), method.Name, CallLocation)
            : GetName(IdentifierKind.Method, Identifiers.GetSignature(GetRootMethod(method.OriginalDefinition)), method.Name, CallLocation);

        writer.Write(Name, NameCounterpart);
        CheckStringTypeArguments(method.TypeParameters, method.TypeArguments, CallLocation);

        List<NullableForm> FormList = GetNullableForms(method, CallLocation);

        if (!method.TypeArguments.IsEmpty || FormList.Count > 0)
        {
            writer.Write("<", NameCounterpart);

            for (int i = 0; i < method.TypeArguments.Length; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", NameCounterpart);

                WriteType(writer, method.TypeArguments[i], NameCounterpart, CallLocation);
            }

            WriteNullableTypeArguments(writer, method, FormList, NameCounterpart, CallLocation);
            writer.Write(">", NameCounterpart);
        }

        WriteArguments(writer, arguments, NameCounterpart);
    }

    // In a constructor of a structure, a field or an auto-property of this is the local variable of its field.
    private bool IsStructureLocal(IMemberReferenceOperation reference)
        => CurrentBody is { StructureMembers: HashSet<ISymbol> MemberSet } &&
           reference.Instance is IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } &&
           MemberSet.Contains(reference.Member.OriginalDefinition);

    private static Counterpart GetCallNameCounterpart(SyntaxNode syntax)
        => syntax switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax Access } => Counterpart.Of(Access.Name),
            InvocationExpressionSyntax Invocation => Counterpart.Of(Invocation.Expression),
            MemberAccessExpressionSyntax Access => Counterpart.Of(Access.Name),
            _ => Counterpart.Of(syntax),
        };

    // <<#type>><<classTypeArguments>>., with the trait of a class, the datatype of a structure, an interface, or the fixed name of an integer type or of char.
    private void WriteStaticPrefix(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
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

        RequireType(type);
        writer.Write(GetTypeName(type, Kind, location), counterpart);
        WriteTypeArguments(writer, type, counterpart, location);
        writer.Write(".", counterpart);
    }

    // <<receiver>>., this., (<<receiver>> as <<containingType>>). for a receiver of a type parameter type, or nothing for an implicit this and for base.
    private void WriteReceiver(DafnyWriter writer, IOperation? instance, INamedTypeSymbol containingType, Counterpart counterpart, out bool isBase)
    {
        isBase = false;

        switch (instance)
        {
            // In the equality function of a record, this is the left parameter.
            case IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } when ThisReplacement is string Replacement:
                writer.WriteText(Replacement, Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;

            // In a constructor of a structure, this is the value built from the local variables of the fields.
            case IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } when CurrentBody?.StructureValue is string StructureValue:
                writer.WriteText(StructureValue, Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;
            case null or IInstanceReferenceOperation { IsImplicit: true }:
                break;
            case IInstanceReferenceOperation { Syntax: BaseExpressionSyntax }:
                isBase = true;
                break;
            case IInstanceReferenceOperation:
                writer.Write("this", Counterpart.Of(instance.Syntax));
                writer.Write(".", counterpart);
                break;
            case IOperation { Type: ITypeParameterSymbol }:
                Counterpart InstanceCounterpart = Counterpart.Of(instance.Syntax);

                writer.Write("(", InstanceCounterpart);
                WriteValue(writer, instance);
                writer.WriteText(" as ", InstanceCounterpart);
                WriteNonNullTypeName(writer, containingType, InstanceCounterpart, instance.Syntax.GetLocation());
                writer.Write(")", InstanceCounterpart);
                writer.Write(".", counterpart);
                break;

            // A constant of an integer type or of char is a number, which Dafny would read with the following dot as a decimal number, and whose type is
            // inferred: (<<constant>> as <<type>>). is written instead.
            case IOperation { ConstantValue.HasValue: true, Type.SpecialType: not SpecialType.System_Boolean and SpecialType ConstantType } when TypeRules.SpecialTypeNameTable.TryGetValue(ConstantType, out string? ConstantTypeName):
                Counterpart ConstantCounterpart = Counterpart.Of(instance.Syntax);

                writer.Write("(", ConstantCounterpart);
                WriteValue(writer, instance);
                writer.WriteText($" as {ConstantTypeName})", ConstantCounterpart);
                writer.Write(".", counterpart);
                break;
            default:
                WriteValue(writer, instance);
                writer.Write(".", counterpart);
                break;
        }
    }

    // (<<arguments>>), in the order of the parameters, with the values of omitted optional arguments.
    // Named arguments written out of the order of the parameters are hoisted, from the first one written before an argument of an earlier parameter, in the order
    // of the source, then all arguments are passed in the order of the parameters, followed by the values of the members of an initializer constructor.
    private void WriteArguments(DafnyWriter writer, ImmutableArray<IArgumentOperation> arguments, Counterpart counterpart, List<IOperation>? extraValues = null, List<string>? extraNames = null, IOperation? leadingValue = null)
    {
        Dictionary<IArgumentOperation, DafnyWriter> HoistedTable = HoistArgumentsOutOfOrder(arguments);
        bool IsFirst = true;
        bool IsAbandoned = false;

        writer.Write("(", counterpart);

        // The receiver of an extension member is the first argument of its implementation method, and is evaluated first.
        if (leadingValue is not null)
        {
            WriteSibling(ref IsAbandoned, () => WriteValue(writer, leadingValue));
            IsFirst = false;
        }

        foreach (IArgumentOperation Argument in arguments.OrderBy(p => p.Parameter?.Ordinal ?? 0))
        {
            // An out argument is a return value of the call, and the argument of a ref parameter is its target, a variable.
            if (Argument.Parameter?.RefKind == RefKind.Out)
                continue;

            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            WriteSibling(ref IsAbandoned, () => WriteArgument(writer, Argument, HoistedTable));
        }

        foreach (IOperation Value in extraValues ?? [])
        {
            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            WriteSibling(ref IsAbandoned, () => WriteValue(writer, Value));
        }

        ThrowIfAbandoned(IsAbandoned);

        foreach (string Name in extraNames ?? [])
        {
            if (!IsFirst)
                writer.WriteText(", ", counterpart);

            IsFirst = false;
            writer.Write(Name, counterpart);
        }

        writer.Write(")", counterpart);
    }

    private void WriteArgument(DafnyWriter writer, IArgumentOperation argument, Dictionary<IArgumentOperation, DafnyWriter> hoistedTable)
    {
        // An in or ref readonly parameter receives a copy of the value, which differs from a reference if the variable can change during the call.
        if (argument.Parameter?.RefKind is RefKind.In or RefKind.RefReadOnlyParameter && argument.Value is IFieldReferenceOperation { Field.IsReadOnly: false } or IArrayElementReferenceOperation)
            throw UnsupportedException.Create(UnsupportedCode.InArgumentAliasing, $"The argument {argument.Value.Syntax} of the in or ref readonly parameter {argument.Parameter.Name} is a field that is not readonly, or an array element.", argument.Value.Syntax.GetLocation());

        if (hoistedTable.TryGetValue(argument, out DafnyWriter? Hoisted))
            writer.Append(Hoisted);
        else if (argument.Parameter is IParameterSymbol Parameter && IsSequenceParameter(Parameter.OriginalDefinition))
            WriteSequenceArgument(writer, argument, Parameter);
        else if (IsWidenedArrayArgument(argument.Value, out IArrayTypeSymbol? Destination))
            WriteWidenedArrayArgument(writer, argument, Destination);
        else
            WriteValue(writer, argument.Value);
    }

    // An array whose elements are not nullable passed to a parameter of a framework function whose elements are, such as a string[] to the string?[] of
    // string.Join: the function cannot store a null in the array, so the conversion is safe, but Dafny arrays are invariant, and the array is copied.
    private bool IsWidenedArrayArgument(IOperation value, [NotNullWhen(true)] out IArrayTypeSymbol? destination)
    {
        destination = null;

        if (value.Parent is not IArgumentOperation { Parameter: { RefKind: RefKind.None, Type: IArrayTypeSymbol ParameterType, ContainingSymbol: IMethodSymbol Method } } ||
            value.Type is not IArrayTypeSymbol { ElementType: { IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } SourceElement } ||
            ParameterType.ElementType is not { NullableAnnotation: NullableAnnotation.Annotated } DestinationElement ||
            !SourceElement.WithNullableAnnotation(NullableAnnotation.Annotated).Equals(DestinationElement, SymbolEqualityComparer.IncludeNullability) ||
            !IsFrameworkFunction(Method))
        {
            return false;
        }

        destination = ParameterType;
        return true;
    }

    // var <<source>>: <<sourceType>> := <<array>>; var <<copy>>: <<type>> := new <<elementType>>[<<source>>.Length](i requires 0 <= i < <<source>>.Length
    // reads <<source>> => <<source>>[i]);, and <<copy>> as the argument.
    private void WriteWidenedArrayArgument(DafnyWriter writer, IArgumentOperation argument, IArrayTypeSymbol destination)
    {
        BodyContext Context = GetCurrentBody(argument);
        Counterpart ValueCounterpart = Counterpart.Of(argument.Value.Syntax);
        Location ValueLocation = argument.Value.Syntax.GetLocation();
        DafnyWriter Value = new();

        WriteValue(Value, argument.Value);

        DafnyWriter Source = WriteValueTemporary(Context, Value, argument.Value.Type ?? destination, ValueCounterpart, ValueLocation);
        DafnyWriter Copy = new();

        Copy.WriteText("new ", ValueCounterpart);
        WriteType(Copy, destination.ElementType, ValueCounterpart, ValueLocation);
        Copy.WriteText("[", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(".Length](i requires 0 <= i < ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(".Length reads ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText(" => ", ValueCounterpart);
        Copy.Append(Source);
        Copy.WriteText("[i])", ValueCounterpart);
        writer.Append(WriteValueTemporary(Context, Copy, destination, ValueCounterpart, ValueLocation));
    }

    private Dictionary<IArgumentOperation, DafnyWriter> HoistArgumentsOutOfOrder(ImmutableArray<IArgumentOperation> arguments)
    {
        Dictionary<IArgumentOperation, DafnyWriter> HoistedTable = [];
        List<IArgumentOperation> WrittenList = [.. arguments.Where(p => p.ArgumentKind != ArgumentKind.DefaultValue)];
        int FirstOutOfOrder = WrittenList.FindIndex(p => WrittenList.Skip(WrittenList.IndexOf(p) + 1).Any(q => q.Parameter?.Ordinal < p.Parameter?.Ordinal));

        if (FirstOutOfOrder < 0)
            return HoistedTable;

        BodyContext Context = GetCurrentBody(WrittenList[FirstOutOfOrder]);

        foreach (IArgumentOperation Argument in WrittenList.Skip(FirstOutOfOrder).Where(p => p.Parameter is IParameterSymbol { RefKind: RefKind.None or RefKind.In or RefKind.RefReadOnlyParameter }))
        {
            DafnyWriter Value = new();

            WriteValue(Value, Argument.Value);
            HoistedTable[Argument] = WriteValueTemporary(Context, Value, Argument.Parameter?.Type ?? Argument.Value.Type ?? throw new InvalidOperationException($"The argument {Argument.Syntax} has no type."), Counterpart.Of(Argument.Syntax), Argument.Syntax.GetLocation());
        }

        return HoistedTable;
    }

    // new <<#name>><<typeArguments>>.<<#constructorName>>(<<arguments>>) for a class, and a call of the static method of the constructor for a structure.
    private void WriteCreation(DafnyWriter writer, IObjectCreationOperation creation)
    {
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : Counterpart.Of(creation.Syntax);

        if (creation.Type is not INamedTypeSymbol CreatedType || creation.Constructor is not IMethodSymbol CreatedConstructor)
            throw new InvalidOperationException($"The creation {creation.Syntax} has no type or no constructor.");

        // A type of another compilation of the list is created with the symbols of its source.
        INamedTypeSymbol Type = ToSourceType(CreatedType);
        IMethodSymbol Constructor = ToSourceSymbol(CreatedConstructor);

        if (TryWriteExternalValueCreation(writer, creation, Type, Constructor))
            return;

        if (Type.DeclaringSyntaxReferences.IsEmpty)
        {
            if (!framework.TryGetType(Type.OriginalDefinition, out _) && !IsExternalType(Type.OriginalDefinition))
                throw CreateUnresolvedTypeException(Type, CreationLocation);

            if (!framework.IsDeclaredMethod(Constructor.OriginalDefinition) && !IsDeclaredExternalMethod(Constructor))
                throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The constructor {Constructor.ToDisplayString()} has no source, and is not declared in the CAWD framework.", CreationLocation, Constructor);
        }

        if (creation.Initializer is IObjectOrCollectionInitializerOperation Initializer)
        {
            WriteInitializedCreation(writer, creation, Type, Constructor, Initializer);
            return;
        }

        RequireType(Type);

        string ConstructorName = GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(Constructor.OriginalDefinition), Type.Name, CreationLocation);

        if (IsFrameworkFunction(Constructor))
        {
            WriteRead(writer, creation, p => WriteFunctionCreation(p, creation, Type, ConstructorName, TypeCounterpart, CreationLocation));
            return;
        }

        DafnyWriter Creation = new();

        if (Type.TypeKind == TypeKind.Struct)
        {
            if (Constructor.IsImplicitlyDeclared)
            {
                WriteStructureDefault(writer, Type, TypeCounterpart);
                return;
            }

            WriteStaticPrefix(Creation, Type, TypeCounterpart, CreationLocation);
        }
        else
        {
            Creation.Write("new", Counterpart.Of(creation.Syntax));
            Creation.WriteSpace();
            Creation.Write(GetTypeName(Type, IdentifierKind.Class, CreationLocation), TypeCounterpart);
            WriteTypeArguments(Creation, Type, TypeCounterpart, CreationLocation);
            Creation.Write(".", TypeCounterpart);
        }

        Creation.Write(ConstructorName, TypeCounterpart);
        WriteArguments(Creation, creation.Arguments, TypeCounterpart);

        BodyContext Context = GetCurrentBody(creation);

        if (Context.DirectOperation == creation)
            writer.Append(Creation);
        else
            writer.Append(WriteValueTemporary(Context, Creation, Type, Counterpart.Of(creation.Syntax), CreationLocation));
    }

    // <<#type>>.<<#constructor>>(<<arguments>>): a constructor that the framework declares as a framework function, such as that of a string, which has no
    // identity that the translated code can observe, is a static function of the trait of the type.
    private void WriteFunctionCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, string constructorName, Counterpart typeCounterpart, Location location)
    {
        WriteStaticPrefix(writer, type, typeCounterpart, location);
        writer.Write(constructorName, typeCounterpart);
        WriteArguments(writer, creation.Arguments, typeCounterpart);
    }

    // A read of a pure getter or a framework function is a function call, translated in place. Another read is a call of the get accessor.
    private void WritePropertyRead(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Location ReadLocation = property.Syntax.GetLocation();

        if (IsTaskMember(property.Property))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The member {property.Property.ToDisplayString()} of a task type is not supported here.", ReadLocation);

        if (DeclarationRules.IsExtensionMember(property.Property))
        {
            WriteExtensionPropertyRead(writer, property);
            return;
        }

        if (IsStructureLocal(property))
        {
            writer.Write(GetFieldName(property.Property.OriginalDefinition), Counterpart.Of(property.Syntax));
            return;
        }

        if (IsArrayMember(property.Property))
        {
            WriteRead(writer, property, p => WriteArrayLength(p, property));
            return;
        }

        if (IsNullableMember(property.Property))
        {
            WriteNullableProperty(writer, property);
            return;
        }

        IMethodSymbol Getter = property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no get accessor.");

        if (property.Property.IsIndexer)
        {
            if (!IsFrameworkFunction(Getter))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element access {property.Syntax} is not supported.", ReadLocation);

            WriteRead(writer, property, p => WriteCall(p, property.Instance, Getter, property.Arguments, property.Syntax));
            return;
        }

        IMethodSymbol Resolved = ResolveMember(Getter, ReadLocation);

        if (IsPureGetterRead(Getter))
        {
            WriteRead(writer, property, p => WriteCall(p, property.Instance, Getter, [], property.Syntax));
            return;
        }

        DafnyWriter Call = new();
        WriteCall(Call, property.Instance, Getter, [], property.Syntax);
        WriteMethodCallResult(writer, property, Resolved, Call);
    }
}
