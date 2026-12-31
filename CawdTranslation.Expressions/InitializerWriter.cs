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
/// Translates the creations with an object or collection initializer (see the Object Initializers and Collection Initializers sections of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="normalizations">Translates normalizing accessors.</param>
/// <param name="argumentLists">Translates the receivers, the type arguments and the arguments of calls.</param>
/// <param name="methodCalls">Translates the calls of methods, local functions, functions and extension members, and the reads of properties.</param>
/// <param name="targets">Translates the targets of assignments, with the reads and the stores of their values.</param>
/// <param name="collections">Translates the creations of collections from collection expressions and LINQ calls.</param>
/// <param name="initializerConstructors">Finds the initializer constructors of classes, whose parameters include the values of the members of an object initializer.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class InitializerWriter(SourceCompilations sources, ExcludedCode excluded, DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, DefaultValues defaults, CallParts parts, DependencyTracker dependencies, NormalizationWriter normalizations, ArgumentWriter argumentLists, MethodCallWriter methodCalls, TargetWriter targets, CollectionWriter collections, InitializerConstructors initializerConstructors, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the creation of an object into a temporary variable, with an initializer constructor if the initializer assigns <see langword="init"/> or required members, followed by the assignments of the other members, in order.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <param name="type">The created type.</param>
    /// <param name="constructor">The constructor.</param>
    /// <param name="initializer">The initializer.</param>
    /// <exception cref="UnsupportedException">The initializer is nested, or a value is not supported.</exception>
    /// <remarks>
    /// The object is created into a temporary variable, with the initializer constructor if the initializer assigns init or required members, then the other
    /// members are assigned in order.
    /// </remarks>
    public void WriteInitializedCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor, IObjectOrCollectionInitializerOperation initializer)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : CreationCounterpart;
        List<ISimpleAssignmentOperation> AssignmentList = GetInitializerAssignments(initializer);
        List<ISimpleAssignmentOperation> InitList = [.. AssignmentList.Where(p => initializerConstructors.IsInitMember(GetMember(p)))];

        if (type.TypeKind == TypeKind.Struct)
        {
            WriteInitializedStructure(writer, creation, type, constructor, initializer);
            return;
        }

        bool IsHoistingInitValues = InitList.Any(p => analysis.NeedsHoisting(p.Value));

        if (IsHoistingInitValues)
            CheckHoistedInitValues(creation, type, constructor, InitList);

        List<ISymbol> InitMembers = InitializerConstructors.OrderMembers(type, InitList.Select(GetMember));
        List<IOperation> InitValues = [.. InitMembers.Select(p => InitList.First(q => GetMember(q).OriginalDefinition.Equals(p, SymbolEqualityComparer.Default)).Value)];
        List<string>? InitNames = null;
        DafnyWriter Creation = new();

        // The values are evaluated before the creation, in the order of the source, rather than after the constructor as in C#, which is equivalent since the
        // constructor has no effect that they could observe. They are then passed in the order of the members of the constructor.
        if (IsHoistingInitValues)
        {
            Dictionary<ISymbol, string> TemporaryTable = new(SymbolEqualityComparer.Default);

            foreach (ISimpleAssignmentOperation Assignment in InitList)
                TemporaryTable[GetMember(Assignment).OriginalDefinition] = WriteInitValueTemporary(Context, Assignment);

            InitNames = [.. InitMembers.Select(p => TemporaryTable[p])];
            InitValues = [];
        }

        dependencies.RequireType(type);
        names.RecordUse(constructor);
        Creation.Write("new", CreationCounterpart);
        Creation.WriteSpace();
        Creation.Write(names.GetTypeName(type, IdentifierKind.Class, CreationLocation), TypeCounterpart);
        types.WriteTypeArguments(Creation, type, TypeCounterpart, CreationLocation);
        Creation.Write(".", TypeCounterpart);
        Creation.Write(names.GetName(IdentifierKind.Constructor, InitializerConstructors.GetConstructorId(constructor.OriginalDefinition, InitMembers), type.Name, CreationLocation), TypeCounterpart);
        argumentLists.WriteArguments(Creation, creation.Arguments, TypeCounterpart, InitValues, InitNames);
        Context.Checks?.WriteCallCheck(CreationCounterpart);
        Context.Facts?.WriteCallFacts(constructor, Creation.Text, CreationCounterpart);

        DafnyWriter Temporary = hoister.WriteValueTemporary(Context, Creation, type, CreationCounterpart, CreationLocation);

        WriteRemainingInitializers(Context, Temporary, initializer, InitList);
        writer.Append(Temporary);
    }

    // The values can be evaluated before the creation only if neither the arguments nor the constructor have effects.
    private void CheckHoistedInitValues(IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor, List<ISimpleAssignmentOperation> initList)
    {
        if (!creation.Arguments.Any(p => analysis.NeedsHoisting(p.Value)) && IsEffectFreeConstructor(type, constructor))
            return;

        ISimpleAssignmentOperation Hoisted = initList.First(p => analysis.NeedsHoisting(p.Value));

        throw UnsupportedException.Create(UnsupportedCode.InitializerValueWithCall, $"The value of the member {GetMember(Hoisted).Name} in the initializer of {creation.Syntax} contains a call.", Hoisted.Syntax.GetLocation());
    }

    // The elements added to a collection, and the assignments of the members that the constructor does not initialize.
    private void WriteRemainingInitializers(BodyContext context, DafnyWriter instance, IObjectOrCollectionInitializerOperation initializer, List<ISimpleAssignmentOperation> initList)
    {
        foreach (IOperation Item in initializer.Initializers)
        {
            if (Item is IInvocationOperation Add)
                WriteAddCall(context, instance, Add);
            else if (Item is ISimpleAssignmentOperation Assignment && !initList.Contains(Assignment))
                WriteMemberAssignment(context, instance, Assignment);
        }
    }

    // The structure is created into a temporary variable, and the members of the initializer are assigned with a datatype update, as for a with expression:
    // <<temporary>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>).
    private void WriteInitializedStructure(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor, IObjectOrCollectionInitializerOperation initializer)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : CreationCounterpart;
        HashSet<ISymbol> FieldSet = new(DeclarationRules.GetInstanceFields(type.OriginalDefinition).Select(p => p.Member), SymbolEqualityComparer.Default);
        List<ISimpleAssignmentOperation> AssignmentList = GetInitializerAssignments(initializer);

        if (initializer.Initializers.Length != AssignmentList.Count)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection initializer of the structure creation {creation.Syntax} is not supported.", CreationLocation);

        foreach (ISimpleAssignmentOperation Assignment in AssignmentList.Where(p => !FieldSet.Contains(GetMember(p).OriginalDefinition)))
            throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {GetMember(Assignment).Name} in the initializer of {creation.Syntax} is not a field or an auto-property.", Assignment.Syntax.GetLocation());

        // The fields of a structure that is not translated are not declared.
        if (excluded.IsExcludedType(type))
            throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The object initializer of {creation.Syntax} applies to {type.ToDisplayString()}, which is not translated.", CreationLocation);

        DafnyWriter Creation = new();

        dependencies.RequireType(type);

        if (constructor.IsImplicitlyDeclared)
        {
            defaults.WriteStructureDefault(Creation, type, TypeCounterpart);
        }
        else
        {
            parts.WriteStaticPrefix(Creation, type, TypeCounterpart, CreationLocation);
            Creation.Write(names.GetConstructorName(constructor, CreationLocation), TypeCounterpart);
            argumentLists.WriteArguments(Creation, creation.Arguments, TypeCounterpart);
            Context.Checks?.WriteCallCheck(CreationCounterpart);
        }

        DafnyWriter Temporary = hoister.WriteValueTemporary(Context, Creation, type, CreationCounterpart, CreationLocation);
        Counterpart InitializerCounterpart = Counterpart.Of(initializer.Syntax);

        writer.Append(Temporary);
        writer.WriteText(".(", InitializerCounterpart);

        for (int i = 0; i < AssignmentList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", InitializerCounterpart);

            writer.Write(names.GetFieldName(GetMember(AssignmentList[i]).OriginalDefinition), Counterpart.Of(AssignmentList[i].Target.Syntax));
            writer.WriteText(" := ", InitializerCounterpart);
            normalizations.WriteNormalizedValue(writer, GetMember(AssignmentList[i]).OriginalDefinition, p => valueWriter.WriteValue(p, AssignmentList[i].Value));
        }

        writer.Write(")", InitializerCounterpart);
    }

    // A constructor whose call has no effect that a call in the value of an init member could observe: the constructor of a class that derives from object,
    // implicit or without call or creation in its body and in its constructor initializer, of a class without call or creation in the initializers of its
    // fields and auto-properties.
    private bool IsEffectFreeConstructor(INamedTypeSymbol type, IMethodSymbol constructor)
        => type.BaseType?.SpecialType == SpecialType.System_Object &&
           !DeclarationRules.GetInstanceFields(type.OriginalDefinition).Any(p => p.Initializer is EqualsValueClauseSyntax Initializer && SyntaxNeedsHoisting(Initializer.Value)) &&
           (constructor.IsImplicitlyDeclared || constructor.DeclaringSyntaxReferences.All(p => p.GetSyntax() is not ConstructorDeclarationSyntax Declaration || IsEffectFreeDeclaration(Declaration)));

    // var <<temporary>>: <<type>> := <<value>>;, for the value of an init member evaluated before the creation, and the name of the temporary variable.
    private string WriteInitValueTemporary(BodyContext context, ISimpleAssignmentOperation assignment)
    {
        Counterpart ValueCounterpart = Counterpart.Of(assignment.Value.Syntax);
        Location ValueLocation = assignment.Value.Syntax.GetLocation();
        ITypeSymbol Type = assignment.Target.Type ?? throw new InvalidOperationException($"The member of {assignment.Syntax} has no type.");
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, assignment.Value);

        string Name = context.CreateTemporary();

        BodyText.WriteTemporary(context, Name, p => types.WriteType(p, Type, ValueCounterpart, ValueLocation), Value, ValueCounterpart);
        return Name;
    }

    // <<temporary>>.<<#add>>(<<arguments>>);, the call of the Add method for an element of a collection initializer, translated as an expression statement.
    private void WriteAddCall(BodyContext context, DafnyWriter temporary, IInvocationOperation add)
    {
        Counterpart ElementCounterpart = Counterpart.Of(add.Syntax);
        IMethodSymbol Method = members.ResolveMember(add.TargetMethod, add.Syntax.GetLocation());
        DafnyWriter Call = new();

        methodCalls.WriteCall(Call, add.Instance, add.TargetMethod, add.Arguments, add.Syntax, temporary);
        collections.WriteAddStatement(context, Method, add.TargetMethod.ReturnType, Call, ElementCounterpart);
    }

    // <<temporary>>.<<#field>> := <<value>>;, or <<temporary>>.<<#setName>>(<<value>>); for a property.
    private void WriteMemberAssignment(BodyContext context, DafnyWriter temporary, ISimpleAssignmentOperation assignment)
    {
        Counterpart MemberCounterpart = Counterpart.Of(assignment.Target.Syntax);
        ISymbol Member = GetMember(assignment);
        DafnyWriter Prefix = new();

        Prefix.Append(temporary);
        Prefix.Write(".", MemberCounterpart);

        if (Member is IFieldSymbol Field)
        {
            members.CheckDeclaredField(Field, assignment.Target.Syntax.GetLocation());

            DafnyWriter Variable = new();

            Variable.Append(Prefix);
            Variable.Write(names.GetFieldName(Field.OriginalDefinition), MemberCounterpart);
            targets.AddFieldTarget(Variable, Field);
            targets.WriteStore(context, Variable, Prefix, property: null, hoister.TranslateValue(context, assignment.Value, isDirect: targets.IsDirectTarget(Variable)), MemberCounterpart, MemberCounterpart);
        }
        else
        {
            targets.WriteStore(context, variable: null, Prefix, (IPropertySymbol)Member, hoister.TranslateValue(context, assignment.Value), MemberCounterpart, MemberCounterpart);
        }
    }

    // The assignments of an object initializer, which must not be nested initializers or index initializers.
    private static List<ISimpleAssignmentOperation> GetInitializerAssignments(IObjectOrCollectionInitializerOperation initializer)
    {
        List<ISimpleAssignmentOperation> AssignmentList = [];

        foreach (IOperation Item in initializer.Initializers)
        {
            if (Item is ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation { Property.IsIndexer: false } } Assignment)
                AssignmentList.Add(Assignment);
            else if (Item is not IInvocationOperation)
                throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The initializer {Item.Syntax} is a nested initializer or an index initializer.", Item.Syntax.GetLocation());
        }

        return AssignmentList;
    }

    // The assigned member, with the symbol of its source if it is a member of another compilation of the list.
    private ISymbol GetMember(ISimpleAssignmentOperation assignment)
        => sources.ToSourceSymbol(((IMemberReferenceOperation)assignment.Target).Member);

    // A constructor declaration whose body only assigns members of this, with values without call or creation, and whose constructor initializer has no call or
    // creation. Another statement, such as the increment of a static property, could have an effect without a call.
    private bool IsEffectFreeDeclaration(ConstructorDeclarationSyntax declaration)
        => (declaration.Body is null || declaration.Body.Statements.All(p => p is ExpressionStatementSyntax Statement && IsOwnMemberAssignment(Statement.Expression))) &&
           (declaration.ExpressionBody is null || IsOwnMemberAssignment(declaration.ExpressionBody.Expression)) &&
           (declaration.Initializer is null || !SyntaxNeedsHoisting(declaration.Initializer));

    // Whether the operations of a node contain a hoisted part.
    private bool SyntaxNeedsHoisting(SyntaxNode node)
        => sources.FindOperation(node) is not IOperation Operation || analysis.FindHoistedPart(Operation, isEffectChecked: false) is not null;

    // An assignment of a field or an auto-property of this, whose value has no call or creation. The set accessor of another property can have an effect.
    private bool IsOwnMemberAssignment(ExpressionSyntax expression)
        => sources.GetSemanticModel(expression.SyntaxTree).GetOperation(expression) is ISimpleAssignmentOperation { Target: IMemberReferenceOperation { Instance: IInstanceReferenceOperation } Target } Assignment &&
           (Target is IFieldReferenceOperation ||
            (Target is IPropertyReferenceOperation Property && Property.Property.DeclaringSyntaxReferences.All(p => p.GetSyntax() is PropertyDeclarationSyntax Declaration && DeclarationRules.IsAutoProperty(Declaration)))) &&
           !analysis.NeedsHoisting(Assignment.Value);
}
