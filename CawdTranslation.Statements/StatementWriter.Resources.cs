namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the <see langword="foreach"/>, <see langword="using"/> and <see langword="lock"/> statements (see the Statements section of the specification).
/// </content>
internal sealed partial class StatementWriter
{
    private const string LockName = "System.Threading.Lock";
    private const string MonitorName = "System.Threading.Monitor";
    private const string AsyncDisposableName = "System.IAsyncDisposable";
    private const string DisposableName = "System.IDisposable";

    // { var q_k: seq<<<elementType>>> := <<collection>>.Elements(); var j_k: int := 0; while j_k < |q_k| { var <<#name>>: <<type>> := q_k[j_k]; j_k := j_k + 1; <<body>> } },
    // with the array itself and ArrayLength for an array, and with the span itself, get_Length and get_Item for a span, whose elements are read when reached.
    private void WriteForeach(BodyContext context, CommonForEachStatementSyntax statement)
    {
        if (statement.AwaitKeyword != default)
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, "An await foreach statement is not supported.", statement.AwaitKeyword.GetLocation());

        if (statement is ForEachStatementSyntax { Type: RefTypeSyntax RefType })
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, "A ref iteration variable is not supported.", RefType.GetLocation());

        SemanticModel Model = sources.GetSemanticModel(statement.SyntaxTree);
        ForEachStatementInfo Info = Model.GetForEachStatementInfo(statement);
        ILocalSymbol? Local = statement is ForEachStatementSyntax Simple ? Model.GetDeclaredSymbol(Simple) : null;
        IOperation Collection = sources.GetOperation<IOperation>(statement.Expression);
        ITypeSymbol CollectionType = OperationRules.GetDeclaredType(Collection);
        ITypeSymbol ElementType = Info.ElementType ?? throw new InvalidOperationException($"The foreach statement {statement} has no element type.");
        bool IsArray = CollectionType is IArrayTypeSymbol { Rank: 1 };
        bool IsSpanCollection = TypeRules.IsSpan(CollectionType);
        bool IsIndexed = IsArray || IsSpanCollection;
        bool IsChain = LinqRules.IsLinqChain(OperationRules.StripImplicitConversion(Collection)) || analysis.IsSequenceParameterReference(Collection);
        Location CollectionLocation = statement.Expression.GetLocation();

        if (!IsArray && !IsChain && !sequences.IsFrameworkCollection(CollectionType))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollection, $"The collection {statement.Expression} of type {CollectionType.ToDisplayString()} is not an array, a framework collection or a LINQ chain.", CollectionLocation);

        if (IsChain && OperationRules.StripImplicitConversion(Collection) is IInvocationOperation StatefulChain && analysis.IsStatefulLinqCall(StatefulChain))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {statement.Expression} has a lambda that reads mutable state or has effects, and is the collection of a foreach statement.", CollectionLocation);

        if (!Info.ElementConversion.IsImplicit)
            throw UnsupportedException.Create(UnsupportedCode.ForeachExplicitConversion, $"The iteration variable {Local?.Name} needs an explicit conversion from {ElementType.ToDisplayString()}.", statement.GetLocation());

        DafnyWriter Writer = context.Writer;
        Counterpart ForeachCounterpart = Counterpart.Of(statement.ForEachKeyword);
        Counterpart CollectionCounterpart = Counterpart.Of(statement.Expression);
        Counterpart InCounterpart = Counterpart.Of(statement.InKeyword);
        int Number = ++context.ForeachCount;
        string Suffix = Number.ToString(CultureInfo.InvariantCulture);
        string Sequence = $"q_{Suffix}";
        string Index = $"j_{Suffix}";
        List<StatementSyntax> BodyList = GetLoopStatements(statement.Statement, isDo: false, out List<InvocationExpressionSyntax> InvariantList);

        context.ForeachNumberTable[statement] = Number;

        Writer.Write("{", ForeachCounterpart);
        Writer.WriteLine();
        Writer.Indent();

        // The sequence of a chain is evaluated once, before the loop, as the elements of a framework collection.
        DafnyWriter Value = IsChain
            ? hoister.TranslateValue(context, Collection, write: p => _ = sequences.TryWriteSequence(p, Collection, CollectionCounterpart))
            : hoister.TranslateValue(context, Collection, isDirect: IsIndexed);

        Writer.WriteText($"var {Sequence}: ", CollectionCounterpart);

        if (IsIndexed)
            types.WriteType(Writer, CollectionType, CollectionCounterpart, CollectionLocation);
        else
            types.WriteSequenceType(Writer, ElementType, CollectionCounterpart, CollectionLocation);

        Writer.WriteText(" := ", CollectionCounterpart);
        Writer.Append(Value);

        if (!IsIndexed && !IsChain)
            Writer.WriteText($".{SequenceWriter.ElementsName}()", CollectionCounterpart);

        Writer.Write(";", CollectionCounterpart);
        Writer.WriteLine();
        Writer.WriteText($"var {Index}: int := 0;", CollectionCounterpart);
        Writer.WriteLine();
        string Length = IsArray ? $"ArrayLength({Sequence}) as int" :
                        IsSpanCollection ? $"{Sequence}.{arrays.GetIndexedFunctionName((INamedTypeSymbol)CollectionType, ArrayWriter.LengthGetterName, 0, CollectionLocation)}() as int" :
                        $"|{Sequence}|";

        context.Checks?.WriteLoopCheck(ForeachCounterpart);
        Writer.WriteText($"while {Index} < {Length}", ForeachCounterpart);
        Writer.WriteLine();
        WriteInvariantClauses(context, statement, InvariantList, HasPositionBounds(statement, InvariantList) ? $"0 <= {Index} <= {Length}" : null, ForeachCounterpart);
        BodyText.WriteInBlock(Writer, ForeachCounterpart, () =>
        {
            DafnyWriter Element = new();

            Element.WriteText(IsSpanCollection ? $"{Sequence}.{arrays.GetIndexedFunctionName((INamedTypeSymbol)CollectionType, ArrayWriter.ItemGetterName, 1, CollectionLocation)}({Index} as int32)" : $"{Sequence}[{Index}]", InCounterpart);

            if (Local is not null && statement is ForEachStatementSyntax Declared)
            {
                Counterpart NameCounterpart = Counterpart.Of(Declared.Identifier);

                Writer.Write("var", NameCounterpart);
                Writer.WriteSpace();
                Writer.Write(names.GetLocalName(Local), NameCounterpart);
                Writer.WriteText(": ", NameCounterpart);
                types.WriteType(Writer, Local.Type, NameCounterpart, Declared.Identifier.GetLocation());
                Writer.WriteText(" := ", NameCounterpart);
                WriteElementConversion(Writer, Element, Info.ElementConversion, ElementType, Local.Type, InCounterpart, Declared.Identifier.GetLocation());
                Writer.Write(";", NameCounterpart);
                Writer.WriteLine();
                Writer.WriteText($"{Index} := {Index} + 1;", ForeachCounterpart);
                Writer.WriteLine();
            }
            else if (statement is ForEachVariableStatementSyntax Deconstructed)
            {
                // The iteration variable is a temporary variable, deconstructed at the beginning of each iteration.
                DafnyWriter Item = hoister.WriteValueTemporary(context, Element, ElementType, InCounterpart, statement.GetLocation());

                Writer.WriteText($"{Index} := {Index} + 1;", ForeachCounterpart);
                Writer.WriteLine();
                tuples.WriteDeconstructionTargets(context, OperationRules.GetTargetTuple(sources.GetOperation<IOperation>(Deconstructed.Variable)), Item, ElementType);
            }

            context.Checks?.WriteThisFacts(ForeachCounterpart);
            BodyText.WriteJumpTargetBody(context, new JumpTarget(JumpTargetKind.Loop, 0, HasHoistedCondition: false), () => WriteStatements(context, BodyList));
            context.Checks?.WriteLoopCheck(ForeachCounterpart);
        });
        context.Checks?.WriteThisFacts(ForeachCounterpart);
        Writer.Unindent();
        Writer.Write("}", ForeachCounterpart);
        Writer.WriteLine();
    }

    // using (<<declaration>>) <<body>>, or using (<<expression>>) <<body>>.
    private void WriteUsing(BodyContext context, UsingStatementSyntax statement)
    {
        Counterpart UsingCounterpart = Counterpart.Of(statement.UsingKeyword);
        List<StatementSyntax> Body = GetStatements(statement.Statement);

        if (statement.Declaration is VariableDeclarationSyntax Declaration)
        {
            WriteUsingDeclarators(context, Declaration, 0, statement.AwaitKeyword != default, UsingCounterpart, () => WriteStatements(context, Body));
            return;
        }

        IOperation Resource = sources.GetOperation<IOperation>(statement.Expression ?? throw new InvalidOperationException($"The using statement {statement} has no resource."));
        ITypeSymbol Type = OperationRules.GetDeclaredType(Resource);

        // A resource of mpq_t or mpz_t is a value, and its disposal has no effect: only an expression that contains a hoisted part is evaluated.
        if (TypeRules.IsExternalValueType(Type))
        {
            if (analysis.NeedsHoisting(Resource))
                _ = hoister.WriteValueTemporary(context, hoister.TranslateValue(context, Resource, isDirect: true), Type, UsingCounterpart, statement.GetLocation());

            BodyText.WriteInBlock(context.Writer, UsingCounterpart, () => WriteStatements(context, Body));
            return;
        }

        DafnyWriter Value = hoister.WriteValueTemporary(context, hoister.TranslateValue(context, Resource, isDirect: true), Type, UsingCounterpart, statement.GetLocation());

        WriteTryStatement(context, UsingCounterpart, () => WriteStatements(context, Body), writeCatches: null, () => WriteDisposal(context, Value, Type, statement.AwaitKeyword != default, UsingCounterpart, statement.GetLocation()), statement.GetLocation());
    }

    // A using declaration, whose body is the rest of the enclosing block.
    private void WriteUsingDeclaration(BodyContext context, LocalDeclarationStatementSyntax declaration, List<StatementSyntax> rest, Action onRestWritten)
    {
        WriteUsingDeclarators(context, declaration.Declaration, 0, declaration.AwaitKeyword != default, Counterpart.Of(declaration.UsingKeyword), () =>
        {
            onRestWritten();
            WriteStatements(context, rest);
        });
    }

    // Each declarator gives a using statement, nested in the body of the previous one.
    private void WriteUsingDeclarators(BodyContext context, VariableDeclarationSyntax declaration, int index, bool isAwait, Counterpart counterpart, Action writeBody)
    {
        if (index >= declaration.Variables.Count)
        {
            writeBody();
            return;
        }

        VariableDeclaratorSyntax Declarator = declaration.Variables[index];
        ILocalSymbol Local = sources.GetSemanticModel(declaration.SyntaxTree).GetDeclaredSymbol(Declarator) as ILocalSymbol ?? throw new InvalidOperationException($"The declarator {Declarator} declares no local variable.");
        DafnyWriter Resource = new();

        WriteDeclarator(context, declaration, Declarator, counterpart);

        // The disposal of mpq_t or mpz_t has no effect, and the variable is declared as without using.
        if (TypeRules.IsExternalValueType(Local.Type))
        {
            WriteUsingDeclarators(context, declaration, index + 1, isAwait, counterpart, writeBody);
            return;
        }

        Resource.Write(names.GetLocalName(Local), Counterpart.Of(Declarator.Identifier));
        WriteTryStatement(context, counterpart, () => WriteUsingDeclarators(context, declaration, index + 1, isAwait, counterpart, writeBody), writeCatches: null, () => WriteDisposal(context, Resource, Local.Type, isAwait, counterpart, Declarator.GetLocation()), declaration.GetLocation());
    }

    // var <<temporary>>: <<type>> := <<expression>>; <<enter>> try <<body>> finally { <<exit>> }, with the methods of System.Threading.Monitor, or those of
    // System.Threading.Lock.
    private void WriteLock(BodyContext context, LockStatementSyntax statement)
    {
        Counterpart LockCounterpart = Counterpart.Of(statement.LockKeyword);
        Location LockLocation = statement.GetLocation();
        IOperation Expression = sources.GetOperation<IOperation>(statement.Expression);
        ITypeSymbol Type = OperationRules.GetDeclaredType(Expression);
        bool IsLock = Type is INamedTypeSymbol LockType && AttributeRules.GetFullName(LockType) == LockName;

        if (Type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Named)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLockType, $"The lock on {statement.Expression} of type {Type.ToDisplayString()} is not supported.", LockLocation);

        DafnyWriter Value = hoister.TranslateValue(context, Expression, isDirect: true);
        string Temporary = context.CreateTemporary();
        DafnyWriter Target = new();

        BodyText.WriteTemporary(context, Temporary, p => conversions.WriteNonNullTypeName(p, Named, LockCounterpart, LockLocation), Value, LockCounterpart);
        Target.Write(Temporary, LockCounterpart);

        INamedTypeSymbol MethodType = IsLock ? Named : sources.FindType(MonitorName) ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {MonitorName} is not found.", LockLocation);

        WriteLockCall(context, MethodType, "Enter", Target, IsLock, LockCounterpart, LockLocation);
        WriteTryStatement(context, LockCounterpart, () => WriteStatements(context, GetStatements(statement.Statement)), writeCatches: null, () => WriteLockCall(context, MethodType, "Exit", Target, IsLock, LockCounterpart, LockLocation), LockLocation);
    }

    // The conversion of an element to the type of the iteration variable: none for an identity or a reference conversion, as for an implicit numeric conversion,
    // and HasValue(<<element>>) for a conversion to the nullable value type of the element type.
    private void WriteElementConversion(DafnyWriter writer, DafnyWriter element, Conversion conversion, ITypeSymbol elementType, ITypeSymbol variableType, Counterpart counterpart, Location location)
    {
        if (conversion.IsIdentity)
        {
            writer.Append(element);
        }
        else if (conversion.IsReference)
        {
            conversions.CheckFollowedBase(variableType, elementType, "The iteration variable", location);
            writer.Append(element);
        }
        else if (conversion.IsNumeric && TypeRules.IsNumericSource(elementType) && TypeRules.IsIntegerType(variableType))
        {
            conversions.WriteNumericConversion(writer, p => p.Append(element), elementType, variableType, counterpart);
        }
        else if (conversion.IsNullable && TypeRules.IsNullableOf(variableType, elementType))
        {
            WriteNullableWrap(writer, element, counterpart);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of the elements of type {elementType.ToDisplayString()} to {variableType.ToDisplayString()} is not supported.", location);
        }
    }

    // <<resource>>.<<#dispose>>();, in if <<resource>> != null { ... } if the resource can be null.
    private void WriteDisposal(BodyContext context, DafnyWriter resource, ITypeSymbol type, bool isAwait, Counterpart counterpart, Location location)
    {
        string InterfaceName = isAwait ? AsyncDisposableName : DisposableName;
        INamedTypeSymbol? Disposable = sources.FindType(InterfaceName);
        IMethodSymbol? DisposeMember = Disposable?.GetMembers(isAwait ? "DisposeAsync" : nameof(IDisposable.Dispose)).OfType<IMethodSymbol>().FirstOrDefault();

        if (Disposable is null || DisposeMember is null || type.TypeKind is not (TypeKind.Class or TypeKind.Interface) ||
            !(type.Equals(Disposable, SymbolEqualityComparer.Default) || type.AllInterfaces.Contains(Disposable, SymbolEqualityComparer.Default)))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedResource, $"The resource of type {type.ToDisplayString()} is not a class or an interface that implements {InterfaceName}.", location);
        }

        IMethodSymbol Dispose = type.FindImplementationForInterfaceMember(DisposeMember) as IMethodSymbol ?? DisposeMember;
        DafnyWriter Call = new();

        Call.Append(resource);
        Call.Write(".", counterpart);
        Call.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Dispose.OriginalDefinition)), Dispose.Name, location), counterpart);
        Call.WriteText("()", counterpart);

        if (TypeRules.CanBeNull(type))
        {
            context.Writer.WriteText("if ", counterpart);
            context.Writer.Append(resource);
            context.Writer.WriteText(" != null", counterpart);
            context.Writer.WriteLine();
            BodyText.WriteInBlock(context.Writer, counterpart, () => WriteCallStatement(context, members.ResolveMember(Dispose, location), Call, counterpart));
        }
        else
        {
            WriteCallStatement(context, members.ResolveMember(Dispose, location), Call, counterpart);
        }
    }

    // <<temporary>>.<<#name>>() for a Lock, and <<#monitor>>.<<#name>>(<<temporary>>) otherwise.
    private void WriteLockCall(BodyContext context, INamedTypeSymbol methodType, string name, DafnyWriter target, bool isLock, Counterpart counterpart, Location location)
    {
        IMethodSymbol Method = methodType.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(p => isLock ? !p.IsStatic && p.Parameters.IsEmpty : p.IsStatic && p.Parameters.Length == 1 && p.Parameters[0].Type.SpecialType == SpecialType.System_Object)
            ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The method {methodType.ToDisplayString()}.{name} is not found.", location);
        IMethodSymbol Resolved = members.ResolveMember(Method, location);
        DafnyWriter Call = new();

        if (isLock)
        {
            Call.Append(target);
            Call.Write(".", counterpart);
        }
        else
        {
            parts.WriteStaticPrefix(Call, methodType, counterpart, location);
        }

        Call.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Resolved.OriginalDefinition)), name, location), counterpart);
        Call.Write("(", counterpart);

        if (!isLock)
            Call.Append(target);

        Call.Write(")", counterpart);
        WriteCallStatement(context, Resolved, Call, counterpart);
    }

    private static void WriteNullableWrap(DafnyWriter writer, DafnyWriter value, Counterpart counterpart)
    {
        writer.WriteText("HasValue(", counterpart);
        writer.Append(value);
        writer.Write(")", counterpart);
    }

    // <<call>>;, or the hoisted call of a method that can throw.
    private void WriteCallStatement(BodyContext context, IMethodSymbol method, DafnyWriter call, Counterpart counterpart)
    {
        if (analysis.CanThrow(method))
        {
            _ = parts.WriteThrowingCall(context, TypeRules.GetResultType(method), call, counterpart);
            return;
        }

        context.Checks?.WriteCallCheck(counterpart);

        if (TypeRules.GetResultType(method) is not null)
            context.Writer.WriteText("var _ := ", counterpart);

        context.Writer.Append(call);
        context.Writer.Write(";", counterpart);
        context.Writer.WriteLine();
    }
}
