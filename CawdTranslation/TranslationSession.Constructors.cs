namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates fields and constructors, including primary constructors (see the Fields, Constructors and Primary Constructors sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets the instance fields of a class or a structure, in the order of declaration: the backing fields of the properties of the positional parameters of a record, the fields and the backing fields of the auto-properties, in the order of the parts, then the fields of the captured parameters of a primary constructor.
    /// </summary>
    /// <param name="type">The class or the structure.</param>
    /// <returns>The fields.</returns>
    public static List<InstanceField> GetInstanceFields(INamedTypeSymbol type)
    {
        List<InstanceField> FieldList = [];
        List<TypeDeclarationSyntax> Parts = GetDeclarations<TypeDeclarationSyntax>(type);

        foreach (TypeDeclarationSyntax Part in Parts)
            foreach (ParameterSyntax Parameter in Part.ParameterList?.Parameters ?? default)
                if (GetPositionalProperty(type, Parameter) is IPropertySymbol Property)
                    FieldList.Add(new(Property, Property.Type, Parameter.Identifier, Initializer: null, IsReadOnly: true, Property.IsRequired));

        foreach (MemberDeclarationSyntax Member in Parts.SelectMany(p => p.Members))
        {
            if (Member is FieldDeclarationSyntax Declaration)
            {
                foreach (VariableDeclaratorSyntax Declarator in Declaration.Declaration.Variables)
                    if (type.GetMembers(Declarator.Identifier.ValueText).OfType<IFieldSymbol>().FirstOrDefault() is IFieldSymbol { IsStatic: false, IsConst: false } Field)
                        FieldList.Add(new(Field, Field.Type, Declarator.Identifier, Declarator.Initializer, Field.IsReadOnly || type.IsReadOnly, Field.IsRequired));
            }
            else if (Member is PropertyDeclarationSyntax PropertySyntax && IsAutoProperty(PropertySyntax) &&
                     type.GetMembers(PropertySyntax.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault() is IPropertySymbol { IsStatic: false } Property)
            {
                FieldList.Add(new(Property, Property.Type, PropertySyntax.Identifier, PropertySyntax.Initializer, Property.SetMethod is null || Property.SetMethod.IsInitOnly, Property.IsRequired));
            }
        }

        foreach ((IParameterSymbol Parameter, ParameterSyntax Syntax) in GetCapturedParameters(type))
            FieldList.Add(new(Parameter, Parameter.Type, Syntax.Identifier, Initializer: null, IsReadOnly: true, IsRequired: false));

        return FieldList;
    }

    // The property that C# generates for a positional parameter of a record, unless the record declares a property with the same name.
    private static IPropertySymbol? GetPositionalProperty(INamedTypeSymbol type, ParameterSyntax parameter)
        => type.IsRecord
            ? type.GetMembers(parameter.Identifier.ValueText).OfType<IPropertySymbol>().FirstOrDefault(p => p.DeclaringSyntaxReferences.Any(q => q.GetSyntax() == parameter))
            : null;

    /// <summary>
    /// Gets the parameters of the primary constructor of a class or a structure that are captured: used outside the initializers of fields and properties and the arguments of the base class.
    /// </summary>
    /// <param name="type">The class or the structure.</param>
    /// <returns>The captured parameters, with their declarations.</returns>
    /// <exception cref="UnsupportedException">A parameter is assigned.</exception>
    public static List<(IParameterSymbol Parameter, ParameterSyntax Syntax)> GetCapturedParameters(INamedTypeSymbol type)
    {
        List<(IParameterSymbol Parameter, ParameterSyntax Syntax)> CapturedList = [];

        if (GetPrimaryConstructor(type) is not (IMethodSymbol Constructor, TypeDeclarationSyntax Declaration) || Declaration.ParameterList is not ParameterListSyntax ParameterList)
            return CapturedList;

        foreach (IParameterSymbol Parameter in Constructor.Parameters)
        {
            List<IdentifierNameSyntax> UseList = [.. GetDeclarations<TypeDeclarationSyntax>(type).SelectMany(p => p.DescendantNodes()).OfType<IdentifierNameSyntax>().Where(p => IsUseOf(p, Parameter))];

            foreach (IdentifierNameSyntax Use in UseList)
                if ((Use.Parent is AssignmentExpressionSyntax Assignment && Assignment.Left == Use) || Use.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax)
                    throw UnsupportedException.Create(UnsupportedCode.AssignedPrimaryConstructorParameter, $"The parameter {Parameter.Name} of the primary constructor of {type.ToDisplayString()} is assigned.", Use.GetLocation());

            if (UseList.Any(p => !p.Ancestors().Any(q => q is EqualsValueClauseSyntax or PrimaryConstructorBaseTypeSyntax)))
                CapturedList.Add((Parameter, ParameterList.Parameters[Parameter.Ordinal]));
        }

        return CapturedList;
    }

    private static bool IsUseOf(IdentifierNameSyntax name, IParameterSymbol parameter)
        => name.Identifier.ValueText == parameter.Name &&
           parameter.ContainingAssembly is ISourceAssemblySymbol Source &&
           SymbolEqualityComparer.Default.Equals(Source.Compilation.GetSemanticModel(name.SyntaxTree).GetSymbolInfo(name).Symbol, parameter);

    /// <summary>
    /// Gets the primary constructor of a class or a structure, with the declaration of the type that has its parameter list.
    /// </summary>
    /// <param name="type">The class or the structure.</param>
    /// <returns>The constructor and the declaration, or <see langword="null"/> if the type has no primary constructor.</returns>
    public static (IMethodSymbol Constructor, TypeDeclarationSyntax Declaration)? GetPrimaryConstructor(INamedTypeSymbol type)
    {
        foreach (IMethodSymbol Constructor in type.InstanceConstructors)
            if (Constructor.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<TypeDeclarationSyntax>().FirstOrDefault() is TypeDeclarationSyntax Declaration)
                return (Constructor, Declaration);

        return null;
    }

    /// <summary>
    /// Gets whether a constructor is the copy constructor that C# generates for a record, which is not translated.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <returns><see langword="true"/> if the constructor is the generated copy constructor; otherwise, <see langword="false"/>.</returns>
    public static bool IsGeneratedCopyConstructor(IMethodSymbol constructor)
        => constructor.ContainingType.IsRecord && constructor.IsImplicitlyDeclared && constructor.Parameters.Length == 1 &&
           constructor.Parameters[0].Type.Equals(constructor.ContainingType, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a type has a default value: the value of a field before any initializer or constructor runs.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type has a default value; otherwise, <see langword="false"/>.</returns>
    public bool HasDefault(ITypeSymbol type)
        => IsIntegerType(type) || IsFloatType(type) || type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char || type.TypeKind == TypeKind.Enum ||
           type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
           (type is INamedTypeSymbol { IsTupleType: true } Tuple && Tuple.TupleElements.All(p => HasDefault(p.Type))) ||
           (type.IsReferenceType && type.TypeKind != TypeKind.Delegate && type is not ITypeParameterSymbol && CanBeNull(type)) ||
           (type is INamedTypeSymbol Structure && HasStructureDefault(Structure));

    private void WriteDefault(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart)
    {
        if (type is INamedTypeSymbol Structure && HasStructureDefault(Structure))
        {
            WriteStructureDefault(writer, Structure, counterpart);
        }
        else if (IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || type.TypeKind == TypeKind.Enum)
        {
            writer.Write("0", counterpart);
        }
        else if (IsFloatType(type))
        {
            writer.WriteText(FormatFloat(0, GetFloatSize(type)), counterpart);
        }
        else if (type.SpecialType == SpecialType.System_Boolean)
        {
            writer.Write("false", counterpart);
        }
        else if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T || IsExternalValueType(type))
        {
            writer.Write("NoValue", counterpart);
        }
        else if (type is INamedTypeSymbol { IsTupleType: true } Tuple)
        {
            writer.Write("(", counterpart);

            for (int i = 0; i < Tuple.TupleElements.Length; i++)
            {
                if (i > 0)
                {
                    writer.Write(",", counterpart);
                    writer.WriteSpace();
                }

                WriteDefault(writer, Tuple.TupleElements[i].Type, counterpart);
            }

            writer.Write(")", counterpart);
        }
        else
        {
            writer.Write("null", counterpart);
        }
    }

    // var <<#name>>: <<type>>, or const for a readonly field, the backing field of a property with no set accessor, or a captured parameter.
    private void WriteField(DafnyWriter writer, InstanceField field, Action<DafnyWriter>? writeValue = null)
    {
        Counterpart NameCounterpart = Counterpart.Of(field.Identifier);
        Location NameLocation = field.Identifier.GetLocation();
        TypeSyntax? TypeSyntax = field.Identifier.Parent switch
        {
            PropertyDeclarationSyntax Property => Property.Type,
            ParameterSyntax Parameter => Parameter.Type,
            _ => null,
        };

        if (field.Member is IFieldSymbol Field)
        {
            FieldDeclarationSyntax Declaration = Field.DeclaringSyntaxReferences[0].GetSyntax().AncestorsAndSelf().OfType<FieldDeclarationSyntax>().First();
            TypeSyntax = Declaration.Declaration.Type;

            if (Declaration.Modifiers.Any(SyntaxKind.VolatileKeyword))
                throw UnsupportedException.Create(UnsupportedCode.SharedState, $"The volatile field {Field.Name} is not supported.", NameLocation);

            CheckMemberModifiers(Declaration.Modifiers, [SyntaxKind.ReadOnlyKeyword, SyntaxKind.NewKeyword, SyntaxKind.RequiredKeyword, SyntaxKind.StaticKeyword], Field);
            CheckAttributes(Field, AttributeTarget.Other);
        }

        writer.Write(field.IsReadOnly ? "const" : "var", NameCounterpart);
        writer.WriteSpace();
        writer.Write(GetFieldName(field.Member), NameCounterpart);
        writer.Write(":", NameCounterpart);
        writer.WriteSpace();
        WriteType(writer, field.Type, TypeSyntax is null ? NameCounterpart : Counterpart.Of(TypeSyntax), NameLocation);
        writeValue?.Invoke(writer);
        writer.WriteLine();
    }

    /// <summary>
    /// Gets the name of a field: a field, the backing field of an auto-property, named after the documentation comment ID of the property, or the field of a captured parameter, named after the parameter.
    /// </summary>
    /// <param name="member">The field, the property or the parameter.</param>
    /// <returns>The name.</returns>
    public string GetFieldName(ISymbol member)
        => member is IParameterSymbol Parameter
            ? GetName(IdentifierKind.Field, Identifiers.GetLocalId(Identifiers.GetMemberId(Parameter.ContainingSymbol), Parameter.Name), Parameter.Name, GetLocation(Parameter))
            : GetName(IdentifierKind.Field, Identifiers.GetMemberId(member), member.Name, GetLocation(member));

    private void WriteConstructorBodyMethod(DafnyWriter writer, IMethodSymbol constructor)
    {
        ConstructorLink Link = GetLink(constructor);
        Counterpart NameCounterpart = GetConstructorCounterpart(Link);

        if (Link.Syntax is ConstructorDeclarationSyntax Syntax)
        {
            CheckMemberModifiers(Syntax.Modifiers, [], constructor);
            CheckAttributes(constructor, AttributeTarget.Other);
        }

        writer.Write("method", NameCounterpart);
        writer.WriteSpace();
        writer.Write(GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(constructor), constructor.ContainingType.Name, GetLocation(constructor)), NameCounterpart);
        WriteParameters(writer, constructor, Link.ParameterList);
        writer.WriteLine();
        WriteRequiresClauses(writer, constructor);
        WritePhaseOneFacts(writer, Link);
        WriteBaseFacts(writer, Link);
        WriteThisInvariantClause(writer, constructor);
        WriteFrame(writer, NameCounterpart);
        WriteEnsuresClauses(writer, constructor, isThrowing: false);

        _ = GetPhaseOneAssignments(Link, out List<StatementSyntax> RemainingStatements);
        WriteBody(writer, constructor, Link.Syntax?.Body, RemainingStatements, Link.Syntax?.ExpressionBody, NameCounterpart, isThrowing: false);
    }

    // The Dafny constructor of a C# constructor, or the initializer constructor of a C# constructor and members of object initializers, which gets their values.
    private void WriteConstructor(DafnyWriter writer, IMethodSymbol constructor, List<ISymbol>? initMembers = null)
    {
        List<ConstructorLink> Chain = GetChain(constructor);
        Counterpart NameCounterpart = GetConstructorCounterpart(Chain[0]);
        List<ISymbol> InitMembers = initMembers ?? [];
        HashSet<ISymbol> InitSet = new(InitMembers, SymbolEqualityComparer.Default);
        string Id = GetConstructorId(constructor, InitMembers);
        List<(string Name, ITypeSymbol Type, Counterpart Counterpart)> InitParameterList = [.. InitMembers.Select(p => (GetName(IdentifierKind.Parameter, Identifiers.GetLocalId(Id, p.Name), p.Name, GetLocation(p)), GetMemberType(p), NameCounterpart))];

        CheckChainAssignments(Chain);

        writer.Write("constructor", NameCounterpart);
        writer.WriteSpace();
        writer.Write(GetName(IdentifierKind.Constructor, Id, constructor.ContainingType.Name, GetLocation(constructor)), NameCounterpart);
        WriteParameters(writer, constructor, Chain[0].ParameterList, InitParameterList);
        writer.WriteLine();
        WriteRequiresClauses(writer, constructor);

        for (int i = 0; i < InitMembers.Count; i++)
            WriteInitMemberRequiresClauses(writer, InitMembers[i], InitParameterList[i].Name);

        WriteFrame(writer, NameCounterpart);

        // The invariant comes first, so that the postconditions can call the members that require it.
        WriteInvariantClause(writer, constructor.ContainingType, NameCounterpart);
        WriteEnsuresClauses(writer, constructor, isThrowing: false);
        writer.Write("{", NameCounterpart);
        writer.WriteLine();
        writer.Indent();

        // The first phase is written in a body context, so that the creations and calls of its values are hoisted before them. A constructor cannot throw.
        WritePrologue(new BodyContext(writer, constructor, isThrowing: false, []), context =>
        {
            WriteDefaults(writer, Chain);
            WriteInitialization(context, Chain, InitSet);

            for (int i = 0; i < InitMembers.Count; i++)
            {
                string Parameter = InitParameterList[i].Name;

                writer.Write(GetFieldName(InitMembers[i]), NameCounterpart);
                writer.WriteText(" := ", NameCounterpart);
                WriteNormalizedValue(writer, InitMembers[i], p => p.Write(Parameter, NameCounterpart));
                writer.Write(";", NameCounterpart);
                writer.WriteLine();
            }
        });

        writer.WriteText("new;", NameCounterpart);
        writer.WriteLine();
        WriteBodyCalls(writer, Chain);

        writer.Unindent();
        writer.Write("}", NameCounterpart);
        writer.WriteLine();
    }

    private static Counterpart GetConstructorCounterpart(ConstructorLink link)
        => link.Syntax is ConstructorDeclarationSyntax Syntax ? Counterpart.Of(Syntax.Identifier) :
           link.Primary is TypeDeclarationSyntax Primary ? Counterpart.Of(Primary.Identifier) :
           CounterpartOf(link.Class);

    private static ConstructorLink GetLink(IMethodSymbol constructor)
    {
        List<SyntaxNode> SyntaxList = [.. constructor.DeclaringSyntaxReferences.Select(p => p.GetSyntax())];

        return new(constructor, SyntaxList.OfType<ConstructorDeclarationSyntax>().FirstOrDefault(), SyntaxList.OfType<TypeDeclarationSyntax>().FirstOrDefault());
    }

    // K0 is the translated constructor, and each constructor of the chain calls the next one with its initializer, until a constructor that calls no constructor with source.
    private List<ConstructorLink> GetChain(IMethodSymbol constructor)
    {
        List<ConstructorLink> Chain = [];

        for (IMethodSymbol? Current = constructor; Current is not null; Current = GetNextConstructor(Chain[^1]))
            Chain.Add(GetLink(Current));

        return Chain;
    }

    private IMethodSymbol? GetNextConstructor(ConstructorLink link)
    {
        SyntaxNode? Initializer = link.InitializerSyntax;

        if (link.CallsThis && Initializer is not null)
            return GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol;

        INamedTypeSymbol? Base = link.Class.BaseType;

        // An empty initializer calls the parameterless constructor of a base class with source. The initializer of a class derived from a framework class is ignored.
        if (Base is null || Base.SpecialType == SpecialType.System_Object || link.Class.TypeKind == TypeKind.Struct || (Base.DeclaringSyntaxReferences.IsEmpty && framework.TryGetType(Base, out _)))
            return null;

        IMethodSymbol? Target = Initializer is not null
            ? GetSemanticModel(Initializer.SyntaxTree).GetSymbolInfo(Initializer).Symbol as IMethodSymbol
            : Base.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        return Target is null ? null : ToSourceSymbol(Target);
    }

    // The phase one assignments of a constructor are its leading statements that assign a phase one field, a readonly field or a field without default value,
    // with a value that doesn't use this and contains no call, and, for a primary constructor, the assignments of the properties of the positional parameters
    // of a record. The leading statements can also be argument guards, which move to the first phase with them. The other statements remain in the body.
    private List<PhaseOneAssignment> GetPhaseOneAssignments(ConstructorLink link, out List<StatementSyntax> remainingStatements)
    {
        List<PhaseOneAssignment> AssignmentList = [];
        BlockSyntax? Body = link.Syntax?.Body;
        List<StatementSyntax> RemainingList = [];

        remainingStatements = RemainingList;

        if (link.Primary is TypeDeclarationSyntax Primary)
        {
            List<InstanceField> FieldList = GetInstanceFields(link.Class);

            foreach (ParameterSyntax Parameter in Primary.ParameterList?.Parameters ?? default)
                if (GetPositionalProperty(link.Class, Parameter) is IPropertySymbol Property)
                    AssignmentList.Add(new(FieldList.First(p => p.Member.Equals(Property, SymbolEqualityComparer.Default)), Value: null, link.Constructor.Parameters.First(p => p.Name == Parameter.Identifier.ValueText), Parameter.Identifier, Parameter));

            return AssignmentList;
        }

        if (Body is null)
            return AssignmentList;

        SemanticModel Model = GetSemanticModel(Body.SyntaxTree);
        bool IsLeading = true;

        foreach (StatementSyntax Statement in Body.Statements)
        {
            if (IsLeading && GetLeadingAssignment(Statement, link, Model) is PhaseOneAssignment Assignment)
            {
                if (Assignment.Field.IsReadOnly || !HasDefault(Assignment.Field.Type))
                    AssignmentList.Add(Assignment);
                else
                    RemainingList.Add(Statement);
            }
            else if (IsLeading && IsLeadingGuard(Statement, Model))
            {
                // The guard is written in the first phase (see GetFirstPhaseStatements).
            }
            else
            {
                IsLeading = false;
                RemainingList.Add(Statement);
            }
        }

        return AssignmentList;
    }

    private static PhaseOneAssignment? GetLeadingAssignment(StatementSyntax statement, ConstructorLink link, SemanticModel model)
    {
        if (statement is not ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } Assignment })
            return null;

        bool IsTargetOfThis = Assignment.Left is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };

        if (!IsTargetOfThis || model.GetSymbolInfo(Assignment.Left).Symbol is not ISymbol { IsStatic: false, Kind: SymbolKind.Field or SymbolKind.Property } Target || FindInstanceField(Target, link.Class) is not InstanceField Field)
            return null;

        // An auto-property is assigned through its backing field only if its set accessor, if any, does nothing else.
        if (Target is IPropertySymbol { SetMethod: IMethodSymbol Setter } && (Setter.IsVirtual || Setter.IsAbstract || Setter.IsOverride))
            return null;

        bool UsesThisOrCalls = Assignment.Right.DescendantNodesAndSelf().Any(p => p is ThisExpressionSyntax or BaseExpressionSyntax or InvocationExpressionSyntax ||
            (p is IdentifierNameSyntax && model.GetSymbolInfo(p).Symbol is ISymbol { IsStatic: false } Symbol && Symbol.Kind is SymbolKind.Field or SymbolKind.Property or SymbolKind.Method));

        return UsesThisOrCalls ? null : new(Field, Assignment.Right, Parameter: null, Assignment.Left.GetLastToken(), statement);
    }

    // An argument guard is a call of a throw helper, or an if statement without else whose branch is a throw statement. It can be a leading statement if it
    // doesn't use this, explicitly or implicitly, outside of the parts that have a constant value, such as nameof.
    private static bool IsLeadingGuard(StatementSyntax statement, SemanticModel model)
    {
        bool IsGuard = statement switch
        {
            ExpressionStatementSyntax { Expression: InvocationExpressionSyntax Invocation } => model.GetSymbolInfo(Invocation).Symbol is IMethodSymbol Method && IsArgumentGuard(Method),
            IfStatementSyntax { Else: null } If => GetGuardThrow(If.Statement) is not null,
            _ => false,
        };

        return IsGuard && model.GetOperation(statement) is IOperation Operation && !UsesThisOutsideConstants(Operation);
    }

    // The throw statement of the branch of an if statement, alone or in a block.
    private static ThrowStatementSyntax? GetGuardThrow(StatementSyntax branch)
        => branch switch
        {
            ThrowStatementSyntax { Expression: not null } Throw => Throw,
            BlockSyntax { Statements: [ThrowStatementSyntax { Expression: not null } Throw] } => Throw,
            _ => null,
        };

    private static bool UsesThisOutsideConstants(IOperation operation)
        => !operation.ConstantValue.HasValue &&
           (operation is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } || operation.ChildOperations.Any(UsesThisOutsideConstants));

    // The leading statements of a constructor that are written in the first phase, in their order: its phase one assignments and its argument guards.
    private List<StatementSyntax> GetFirstPhaseStatements(ConstructorLink link)
    {
        _ = GetPhaseOneAssignments(link, out List<StatementSyntax> RemainingStatements);
        HashSet<StatementSyntax> RemainingSet = [.. RemainingStatements];

        return link.Syntax?.Body is BlockSyntax Body ? [.. Body.Statements.Where(p => !RemainingSet.Contains(p))] : [];
    }

    // The instance field of a field or an auto-property of the class or of one of its base classes.
    private static InstanceField? FindInstanceField(ISymbol member, INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            if (member.ContainingType.OriginalDefinition.Equals(Current.OriginalDefinition, SymbolEqualityComparer.Default))
                return GetInstanceFields(Current.OriginalDefinition).FirstOrDefault(p => p.Member.Equals(member.OriginalDefinition, SymbolEqualityComparer.Default));

        return null;
    }

    // Each field without default value must be assigned in the first phase, and each readonly field at most once.
    private void CheckChainAssignments(List<ConstructorLink> chain)
    {
        Dictionary<ISymbol, int> CountTable = new(SymbolEqualityComparer.Default);

        foreach (ConstructorLink Link in chain)
        {
            if (!Link.CallsThis)
                foreach (InstanceField Field in GetInstanceFields(Link.Class).Where(p => p.Initializer is not null || (p.Member is IParameterSymbol && Link.Primary is not null)))
                    CountTable[Field.Member] = GetCount(CountTable, Field.Member) + 1;

            foreach (PhaseOneAssignment Assignment in GetPhaseOneAssignments(Link, out _))
                CountTable[Assignment.Field.Member] = GetCount(CountTable, Assignment.Field.Member) + 1;
        }

        foreach (INamedTypeSymbol Class in chain.Select(p => p.Class).Distinct(SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>())
        {
            foreach (InstanceField Field in GetInstanceFields(Class))
            {
                int Count = GetCount(CountTable, Field.Member);

                if (Count == 0 && !HasDefault(Field.Type) && !Field.IsRequired)
                    throw UnsupportedException.Create(UnsupportedCode.FieldNotInitialized, $"The field {Field.Member.Name} has no default value, and is not assigned in the first phase of the constructor {chain[0].Constructor.ToDisplayString()}.", Field.Identifier.GetLocation());

                if (Count > 1 && Field.IsReadOnly)
                    throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignedTwice, $"The readonly field {Field.Member.Name} is assigned more than once in the first phase of the constructor {chain[0].Constructor.ToDisplayString()}.", Field.Identifier.GetLocation());
            }
        }
    }

    private static int GetCount(Dictionary<ISymbol, int> countTable, ISymbol member)
        => countTable.TryGetValue(member, out int Count) ? Count : 0;

    // For each class of the chain, once, its fields that have a default value and are not readonly get it.
    private void WriteDefaults(DafnyWriter writer, List<ConstructorLink> chain)
    {
        foreach (INamedTypeSymbol Class in chain.Select(p => p.Class).Distinct(SymbolEqualityComparer.Default).Cast<INamedTypeSymbol>())
            foreach (InstanceField Field in GetInstanceFields(Class).Where(p => !p.IsReadOnly && HasDefault(p.Type)))
                WriteDefaultAssignment(writer, Field);
    }

    private void WriteDefaultAssignment(DafnyWriter writer, InstanceField field)
    {
        Counterpart FieldCounterpart = Counterpart.Of(field.Identifier);

        writer.Write(GetFieldName(field.Member), FieldCounterpart);
        writer.WriteText(" := ", FieldCounterpart);
        WriteDefault(writer, field.Type, FieldCounterpart);
        writer.Write(";", FieldCounterpart);
        writer.WriteLine();
    }

    // The members of initSet are assigned from the parameters of an initializer constructor: their initializers and phase one assignments are only evaluated.
    // The argument guards of the first phase are written as statements, between the phase one assignments.
    private void WriteInitialization(BodyContext context, List<ConstructorLink> chain, HashSet<ISymbol> initSet)
    {
        DafnyWriter Writer = context.Writer;

        for (int i = 0; i < chain.Count; i++)
        {
            ConstructorLink Link = chain[i];

            if (!Link.CallsThis)
                WriteFieldInitializers(Writer, Link, chain, initSet);

            if (i + 1 < chain.Count)
                WriteNextParameters(Writer, Link, chain[i + 1].Constructor, chain[i + 1].Constructor.Parameters);
            else if (GetBaseConstructor(Link) is IMethodSymbol BaseConstructor)
                WriteNextParameters(Writer, Link, BaseConstructor, GetUsedParameters(BaseConstructor));
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            List<PhaseOneAssignment> AssignmentList = GetPhaseOneAssignments(chain[i], out _);

            // The assignments of a primary constructor are not statements of a body.
            if (chain[i].Primary is not null)
            {
                foreach (PhaseOneAssignment Assignment in AssignmentList)
                    WritePhaseOneAssignment(Writer, Assignment, isEvaluatedOnly: initSet.Contains(Assignment.Field.Member));

                continue;
            }

            foreach (StatementSyntax Statement in GetFirstPhaseStatements(chain[i]))
            {
                if (AssignmentList.FirstOrDefault(p => p.Statement == Statement) is PhaseOneAssignment Assignment)
                    WritePhaseOneAssignment(Writer, Assignment, isEvaluatedOnly: initSet.Contains(Assignment.Field.Member));
                else
                    RecoverStatement(context, () => WriteStatement(context, Statement));
            }
        }
    }

    // <<#field>> := <<value>>;, or var _ := <<value>>; for a member assigned from a parameter of an initializer constructor, preceded by the asserts of the
    // preconditions of the accessor that the assignment bypasses.
    private void WritePhaseOneAssignment(DafnyWriter writer, PhaseOneAssignment assignment, bool isEvaluatedOnly = false)
    {
        Counterpart StatementCounterpart = Counterpart.Of(assignment.Statement);
        DafnyWriter Assigned = new();
        DafnyWriter Value = new();

        WriteAssignedValue(Assigned, assignment);
        WriteBypassedAsserts(writer, assignment.Field.Member, Assigned);
        WriteNormalizedValue(Value, assignment.Field.Member, p => p.Append(Assigned));
        writer.Write(isEvaluatedOnly ? "var _" : GetFieldName(assignment.Field.Member), Counterpart.Of(assignment.Target));
        writer.WriteText(" := ", StatementCounterpart);
        writer.Append(Value);
        writer.Write(";", StatementCounterpart);
        writer.WriteLine();
    }

    private void WriteAssignedValue(DafnyWriter writer, PhaseOneAssignment assignment)
    {
        if (assignment.Value is ExpressionSyntax Value)
            writer.Append(TranslateExpression(Value));
        else if (assignment.Parameter is IParameterSymbol Parameter)
            writer.Write(GetParameterName(Parameter), Counterpart.Of(assignment.Target));
    }

    // The fields of the captured parameters of a primary constructor, then the initializers of the fields of the class, in order, and the default value of a readonly
    // field that nothing else assigns in the chain.
    private void WriteFieldInitializers(DafnyWriter writer, ConstructorLink link, List<ConstructorLink> chain, HashSet<ISymbol> initSet)
    {
        HashSet<ISymbol> PhaseOneSet = new(chain.Where(p => p.Class.Equals(link.Class, SymbolEqualityComparer.Default)).SelectMany(p => GetPhaseOneAssignments(p, out _)).Select(p => p.Field.Member), SymbolEqualityComparer.Default);
        List<InstanceField> FieldList = GetInstanceFields(link.Class);

        if (link.Primary is TypeDeclarationSyntax Primary)
            foreach (InstanceField Field in FieldList)
                if (Field.Member is IParameterSymbol Captured)
                    WritePhaseOneAssignment(writer, new(Field, Value: null, Captured, Field.Identifier, Field.Identifier.Parent ?? Primary));

        foreach (InstanceField Field in FieldList.Where(p => p.Member is not IParameterSymbol))
        {
            if (Field.Initializer is EqualsValueClauseSyntax Initializer)
            {
                Counterpart InitializerCounterpart = Counterpart.Of(Initializer);
                DafnyWriter Value = TranslateExpression(Initializer.Value);

                writer.Write(initSet.Contains(Field.Member) ? "var _" : GetFieldName(Field.Member), InitializerCounterpart);
                writer.WriteText(" := ", InitializerCounterpart);
                writer.Append(Value);
                writer.Write(";", InitializerCounterpart);
                writer.WriteLine();
            }
            else if (Field.IsReadOnly && !PhaseOneSet.Contains(Field.Member) && !initSet.Contains(Field.Member) && HasDefault(Field.Type))
            {
                WriteDefaultAssignment(writer, Field);
            }
        }
    }

    // The parameters of the next constructor are declared as variables, with the arguments of the initializer of the current one: the values of named
    // arguments, omitted optional arguments and params arrays are those of the call, as given by the semantic model. The arguments are evaluated in the order
    // of the source, and their hoisted parts are written first. Only the given parameters are declared, and the arguments of the other ones are ignored.
    private void WriteNextParameters(DafnyWriter writer, ConstructorLink link, IMethodSymbol next, IEnumerable<IParameterSymbol> parameters)
    {
        HashSet<int> OrdinalSet = [.. parameters.Select(p => p.Ordinal)];

        if (OrdinalSet.Count == 0 || link.InitializerSyntax is not SyntaxNode Initializer)
            return;

        BodyContext Context = GetCurrentBody(GetOperation<IOperation>(Initializer));
        IInvocationOperation Call = GetOperation<IInvocationOperation>(Initializer);
        List<IArgumentOperation> ArgumentList = [.. Call.Arguments.Where(p => OrdinalSet.Contains(p.Parameter?.Ordinal ?? 0))];
        List<int> OrdinalList = [.. ArgumentList.Select(p => p.Parameter?.Ordinal ?? 0)];
        bool IsInOrder = OrdinalList.SequenceEqual(OrdinalList.OrderBy(p => p));
        Dictionary<int, (DafnyWriter Value, SyntaxNode Syntax)> ValueTable = [];

        // Arguments written out of the order of the parameters have their calls hoisted, so that they are evaluated in the order of the source.
        foreach (IArgumentOperation Argument in ArgumentList)
            ValueTable[Argument.Parameter?.Ordinal ?? 0] = (TranslateValue(Context, Argument.Value, isDirect: IsInOrder), Argument.ArgumentKind == ArgumentKind.Explicit ? Argument.Syntax : Initializer);

        foreach (IParameterSymbol Parameter in next.Parameters.Where(p => OrdinalSet.Contains(p.Ordinal)))
        {
            (DafnyWriter Value, SyntaxNode Syntax) = ValueTable[Parameter.Ordinal];
            Counterpart ArgumentCounterpart = Counterpart.Of(Syntax);

            writer.WriteText("var ", ArgumentCounterpart);
            writer.Write(GetParameterName(Parameter), ArgumentCounterpart);
            writer.Write(":", ArgumentCounterpart);
            writer.WriteSpace();
            WriteType(writer, Parameter.Type, ArgumentCounterpart, Syntax.GetLocation());
            writer.WriteText(" := ", ArgumentCounterpart);
            writer.Append(Value);
            writer.Write(";", ArgumentCounterpart);
            writer.WriteLine();
        }
    }

    // The body methods are called from the last constructor of the chain to the first, after the redeclaration of the framework constructor that the last one
    // calls, if it has clauses.
    private void WriteBodyCalls(DafnyWriter writer, List<ConstructorLink> chain)
    {
        WriteBaseConstructorCall(writer, chain[^1]);

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            IMethodSymbol Constructor = chain[i].Constructor;
            Counterpart CallCounterpart = i == 0 ? GetConstructorCounterpart(chain[0]) :
                                          chain[i - 1].Syntax?.Initializer is ConstructorInitializerSyntax Initializer ? Counterpart.Of(Initializer.ThisOrBaseKeyword) :
                                          chain[i - 1].InitializerSyntax is SyntaxNode PrimaryBase ? Counterpart.Of(PrimaryBase) :
                                          GetConstructorCounterpart(chain[i - 1]);
            string BodyName = GetName(IdentifierKind.ConstructorBody, Identifiers.GetMemberId(Constructor), Constructor.ContainingType.Name, GetLocation(Constructor));

            writer.WriteText("this.", CallCounterpart);
            writer.Write(BodyName, CallCounterpart);
            writer.WriteText($"({string.Join(", ", Constructor.Parameters.Select(GetParameterName))});", CallCounterpart);
            writer.WriteLine();
        }
    }

    // The phase one facts of a constructor give requires clauses to its body method: the values of the readonly fields assigned in the first phase from a constant or a parameter.
    private void WritePhaseOneFacts(DafnyWriter writer, ConstructorLink link)
    {
        List<PhaseOneAssignment> FactList = GetPhaseOneAssignments(link, out _);

        if (!link.CallsThis)
        {
            foreach (InstanceField Field in GetInstanceFields(link.Class))
            {
                if (Field.Initializer is EqualsValueClauseSyntax Initializer)
                    FactList.Add(new(Field, Initializer.Value, Parameter: null, Field.Identifier, Initializer));
                else if (Field.Member is IParameterSymbol Captured && link.Primary is TypeDeclarationSyntax Primary)
                    FactList.Add(new(Field, Value: null, Captured, Field.Identifier, Primary));
            }
        }

        writer.Indent();

        foreach (PhaseOneAssignment Fact in FactList.Where(p => p.Field.IsReadOnly && !IsGivenToInitializerConstructor(p.Field.Member) && !IsNormalizedMember(p.Field.Member) && IsFactValue(p, link.Constructor) && SupportsEquality(p.Field.Type)))
        {
            Counterpart NameCounterpart = Counterpart.Of(Fact.Target);

            writer.WriteText("requires this.", NameCounterpart);
            writer.Write(GetFieldName(Fact.Field.Member), NameCounterpart);
            writer.WriteText(" == ", NameCounterpart);
            WriteAssignedValue(writer, Fact);
            writer.WriteLine();
        }

        writer.Unindent();
    }

    // The value of a fact is a constant, or a parameter of the constructor.
    private bool IsFactValue(PhaseOneAssignment assignment, IMethodSymbol constructor)
        => assignment.Value is not ExpressionSyntax Value
            ? assignment.Parameter is not null
            : IsConstantOrParameter(Value) &&
              (GetSemanticModel(Value.SyntaxTree).GetSymbolInfo(Value).Symbol is not IParameterSymbol Parameter || Parameter.ContainingSymbol.Equals(constructor, SymbolEqualityComparer.Default));

    // Dafny cannot compare values of an arrow type, nor tuples that contain them.
    private static bool SupportsEquality(ITypeSymbol type)
        => type.TypeKind != TypeKind.Delegate && (type is not INamedTypeSymbol { IsTupleType: true } Tuple || Tuple.TupleElements.All(p => SupportsEquality(p.Type)));
}
