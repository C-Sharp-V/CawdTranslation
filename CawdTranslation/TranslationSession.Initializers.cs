namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates object initializers, and the initializer constructors that receive the values of their <see langword="init"/> and <see langword="required"/> members (see the Object and Collection Initializers section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string SetsRequiredMembersName = "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute";

    private Dictionary<INamedTypeSymbol, SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>>? InitializerUseTable;

    // The members whose values are given to an initializer constructor: init auto-properties, and required members without default value.
    private bool IsInitMember(ISymbol member)
        => member switch
        {
            IPropertySymbol { SetMethod.IsInitOnly: true } => true,
            IPropertySymbol { IsRequired: true } Property => !HasDefault(Property.Type),
            IFieldSymbol { IsRequired: true } Field => !HasDefault(Field.Type),
            _ => false,
        };

    private static ITypeSymbol GetMemberType(ISymbol member)
        => member is IPropertySymbol Property ? Property.Type
            : member is IFieldSymbol Field ? Field.Type
            : throw new InvalidOperationException($"The member {member.Name} is neither a field nor a property.");

    // The identifier of a constructor, followed by /init/ and the names of the members of an initializer constructor.
    private static string GetConstructorId(IMethodSymbol constructor, List<ISymbol> initMembers)
        => initMembers.Count == 0
            ? Identifiers.GetMemberId(constructor)
            : $"{Identifiers.GetMemberId(constructor)}/init/{string.Join(",", initMembers.Select(p => p.Name))}";

    // The members in the order of their declaration, from the base classes to the created class.
    private static List<ISymbol> OrderMembers(INamedTypeSymbol type, IEnumerable<ISymbol> members)
    {
        List<ISymbol> DeclarationList = [];
        HashSet<ISymbol> MemberSet = new(members.Select(p => p.OriginalDefinition), SymbolEqualityComparer.Default);

        for (INamedTypeSymbol? Current = type.OriginalDefinition; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType?.OriginalDefinition)
            DeclarationList.InsertRange(0, GetInstanceFields(Current).Select(p => p.Member));

        return [.. DeclarationList.Where(MemberSet.Contains)];
    }

    // A class whose chain has required members without default value has no Dafny constructor for a C# constructor without SetsRequiredMembers.
    private bool NeedsInitializerConstructor(INamedTypeSymbol type, IMethodSymbol constructor)
    {
        if (constructor.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == SetsRequiredMembersName))
            return false;

        for (INamedTypeSymbol? Current = type.OriginalDefinition; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType?.OriginalDefinition)
            if (GetInstanceFields(Current).Any(p => p.IsRequired && !HasDefault(p.Type)))
                return true;

        return false;
    }

    /// <summary>
    /// Gets the initializer constructors of a class: the combinations of a C# constructor and members of object initializers that the creations of its compilation use.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The constructors and their members, in the order of their names.</returns>
    private List<(IMethodSymbol Constructor, List<ISymbol> Members)> GetInitializerConstructors(INamedTypeSymbol type)
        => GetInitializerUseTable().TryGetValue(type.OriginalDefinition, out SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>? ConstructorTable)
            ? [.. ConstructorTable.Values]
            : [];

    /// <summary>
    /// Gets whether an object initializer of the compilations gives a member to an initializer constructor, in which case its value is not a phase one fact.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is given to an initializer constructor; otherwise, <see langword="false"/>.</returns>
    private bool IsGivenToInitializerConstructor(ISymbol member)
        => GetInitializerUseTable().Values.SelectMany(p => p.Values).Any(p => p.Members.Contains(member.OriginalDefinition, SymbolEqualityComparer.Default));

    // For each class, the initializer constructors that the creations of the compilations use, by name. The creations are examined once.
    private Dictionary<INamedTypeSymbol, SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>> GetInitializerUseTable()
    {
        if (InitializerUseTable is not null)
            return InitializerUseTable;

        InitializerUseTable = new(SymbolEqualityComparer.Default);

        foreach (SyntaxTree Tree in compilations.SelectMany(p => p.SyntaxTrees))
        {
            SemanticModel Model = GetSemanticModel(Tree);

            foreach (BaseObjectCreationExpressionSyntax Node in Tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (Node.Initializer?.IsKind(SyntaxKind.ObjectInitializerExpression) != true ||
                    Model.GetOperation(Node) is not IObjectCreationOperation { Constructor: IMethodSymbol Constructor, Initializer: IObjectOrCollectionInitializerOperation Initializer })
                {
                    continue;
                }

                // A creation of a type of another compilation of the list uses the initializer constructor of its source.
                INamedTypeSymbol Type = ToSourceType(Constructor.ContainingType.OriginalDefinition);
                IMethodSymbol SourceConstructor = ToSourceSymbol(Constructor.OriginalDefinition);
                List<ISymbol> MemberList = OrderMembers(Type, GetAssignedMembers(Initializer).Select(ToSourceSymbol).Where(IsInitMember));

                if (MemberList.Count == 0)
                    continue;

                if (!InitializerUseTable.TryGetValue(Type, out SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>? ConstructorTable))
                {
                    ConstructorTable = new(StringComparer.Ordinal);
                    InitializerUseTable.Add(Type, ConstructorTable);
                }

                ConstructorTable[GetConstructorId(SourceConstructor, MemberList)] = (SourceConstructor, MemberList);
            }
        }

        return InitializerUseTable;
    }

    private static IEnumerable<ISymbol> GetAssignedMembers(IObjectOrCollectionInitializerOperation initializer)
        => initializer.Initializers.OfType<ISimpleAssignmentOperation>().Select(p => p.Target).OfType<IMemberReferenceOperation>().Select(p => p.Member);

    // The object is created into a temporary variable, with the initializer constructor if the initializer assigns init or required members, then the other
    // members are assigned in order.
    private void WriteInitializedCreation(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor, IObjectOrCollectionInitializerOperation initializer)
    {
        BodyContext Context = GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : CreationCounterpart;
        List<ISimpleAssignmentOperation> AssignmentList = GetInitializerAssignments(initializer);
        List<ISimpleAssignmentOperation> InitList = [.. AssignmentList.Where(p => IsInitMember(GetMember(p)))];

        if (type.TypeKind == TypeKind.Struct)
        {
            WriteInitializedStructure(writer, creation, type, constructor, initializer);
            return;
        }

        foreach (ISimpleAssignmentOperation Assignment in InitList.Where(p => NeedsHoisting(p.Value)))
            throw UnsupportedException.Create(UnsupportedCode.InitializerValueWithCall, $"The value of the member {GetMember(Assignment).Name} in the initializer of {creation.Syntax} contains a call.", Assignment.Syntax.GetLocation());

        List<ISymbol> InitMembers = OrderMembers(type, InitList.Select(GetMember));
        List<IOperation> InitValues = [.. InitMembers.Select(p => InitList.First(q => GetMember(q).OriginalDefinition.Equals(p, SymbolEqualityComparer.Default)).Value)];
        DafnyWriter Creation = new();

        RequireType(type);
        Creation.Write("new", CreationCounterpart);
        Creation.WriteSpace();
        Creation.Write(GetTypeName(type, IdentifierKind.Class, CreationLocation), TypeCounterpart);
        WriteTypeArguments(Creation, type, TypeCounterpart, CreationLocation);
        Creation.Write(".", TypeCounterpart);
        Creation.Write(GetName(IdentifierKind.Constructor, GetConstructorId(constructor.OriginalDefinition, InitMembers), type.Name, CreationLocation), TypeCounterpart);
        WriteArguments(Creation, creation.Arguments, TypeCounterpart, InitValues);

        DafnyWriter Temporary = WriteValueTemporary(Context, Creation, type, CreationCounterpart, CreationLocation);

        foreach (IOperation Item in initializer.Initializers)
        {
            if (Item is IInvocationOperation Add)
                WriteAddCall(Context, Temporary, Add);
            else if (Item is ISimpleAssignmentOperation Assignment && !InitList.Contains(Assignment))
                WriteMemberAssignment(Context, Temporary, Assignment);
        }

        writer.Append(Temporary);
    }

    // The assigned member, with the symbol of its source if it is a member of another compilation of the list.
    private ISymbol GetMember(ISimpleAssignmentOperation assignment)
        => ToSourceSymbol(((IMemberReferenceOperation)assignment.Target).Member);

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

    // <<temporary>>.<<#add>>(<<arguments>>);, the call of the Add method for an element of a collection initializer, translated as an expression statement.
    private void WriteAddCall(BodyContext context, DafnyWriter temporary, IInvocationOperation add)
    {
        Counterpart ElementCounterpart = Counterpart.Of(add.Syntax);
        IMethodSymbol Method = ResolveMember(add.TargetMethod, add.Syntax.GetLocation());
        DafnyWriter Call = new();

        WriteCall(Call, add.Instance, add.TargetMethod, add.Arguments, add.Syntax, temporary);
        WriteAddStatement(context, Method, add.TargetMethod.ReturnType, Call, ElementCounterpart);
    }

    // The call of an Add method as an expression statement: <<call>>;, var _ := <<call>>;, or the call of a throwing method with its exception exit.
    private void WriteAddStatement(BodyContext context, IMethodSymbol method, ITypeSymbol returnType, DafnyWriter call, Counterpart counterpart)
    {
        if (CanThrow(method))
        {
            _ = WriteThrowingCall(context, method.ReturnsVoid ? null : returnType, call, counterpart);
            return;
        }

        if (!method.ReturnsVoid)
            context.Writer.WriteText("var _ := ", counterpart);

        context.Writer.Append(call);
        EndStatement(context.Writer, counterpart);
    }

    // The structure is created into a temporary variable, and the members of the initializer are assigned with a datatype update, as for a with expression:
    // <<temporary>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>).
    private void WriteInitializedStructure(DafnyWriter writer, IObjectCreationOperation creation, INamedTypeSymbol type, IMethodSymbol constructor, IObjectOrCollectionInitializerOperation initializer)
    {
        BodyContext Context = GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Counterpart TypeCounterpart = creation.Syntax is ObjectCreationExpressionSyntax Syntax ? Counterpart.Of(Syntax.Type) : CreationCounterpart;
        HashSet<ISymbol> FieldSet = new(GetInstanceFields(type.OriginalDefinition).Select(p => p.Member), SymbolEqualityComparer.Default);
        List<ISimpleAssignmentOperation> AssignmentList = GetInitializerAssignments(initializer);

        if (initializer.Initializers.Length != AssignmentList.Count)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection initializer of the structure creation {creation.Syntax} is not supported.", CreationLocation);

        foreach (ISimpleAssignmentOperation Assignment in AssignmentList.Where(p => !FieldSet.Contains(GetMember(p).OriginalDefinition)))
            throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {GetMember(Assignment).Name} in the initializer of {creation.Syntax} is not a field or an auto-property.", Assignment.Syntax.GetLocation());

        DafnyWriter Creation = new();

        RequireType(type);

        if (constructor.IsImplicitlyDeclared)
        {
            WriteStructureDefault(Creation, type, TypeCounterpart);
        }
        else
        {
            WriteStaticPrefix(Creation, type, TypeCounterpart, CreationLocation);
            Creation.Write(GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(constructor.OriginalDefinition), type.Name, CreationLocation), TypeCounterpart);
            WriteArguments(Creation, creation.Arguments, TypeCounterpart);
        }

        DafnyWriter Temporary = WriteValueTemporary(Context, Creation, type, CreationCounterpart, CreationLocation);
        Counterpart InitializerCounterpart = Counterpart.Of(initializer.Syntax);

        writer.Append(Temporary);
        writer.WriteText(".(", InitializerCounterpart);

        for (int i = 0; i < AssignmentList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", InitializerCounterpart);

            writer.Write(GetFieldName(GetMember(AssignmentList[i]).OriginalDefinition), Counterpart.Of(AssignmentList[i].Target.Syntax));
            writer.WriteText(" := ", InitializerCounterpart);
            WriteNormalizedValue(writer, GetMember(AssignmentList[i]).OriginalDefinition, p => WriteValue(p, AssignmentList[i].Value));
        }

        writer.Write(")", InitializerCounterpart);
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
            DafnyWriter Variable = new();

            Variable.Append(Prefix);
            Variable.Write(GetFieldName(Field.OriginalDefinition), MemberCounterpart);
            WriteStore(context, Variable, Prefix, property: null, TranslateValue(context, assignment.Value, isDirect: true), MemberCounterpart, MemberCounterpart);
        }
        else
        {
            WriteStore(context, variable: null, Prefix, (IPropertySymbol)Member, TranslateValue(context, assignment.Value), MemberCounterpart, MemberCounterpart);
        }
    }
}
