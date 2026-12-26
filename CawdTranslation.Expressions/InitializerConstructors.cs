namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the initializer constructors of classes, whose parameters include the values of the members of an object initializer (see the Object Initializers section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="defaults">The default values of types.</param>
internal sealed class InitializerConstructors(SourceCompilations sources, ExcludedCode excluded, DefaultValues defaults)
{
    private const string SetsRequiredMembersName = "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute";

    private Dictionary<INamedTypeSymbol, SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>>? InitializerUseTable;

    /// <summary>
    /// Gets whether the value of a member is given to an initializer constructor: an <see langword="init"/> auto-property, or a required member without default value,
    /// of a translated class. A class that is not translated has no initializer constructor: its members are assigned with their accessors after the creation.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the value is given to the constructor; otherwise, <see langword="false"/>.</returns>
    public bool IsInitMember(ISymbol member)
        => !member.DeclaringSyntaxReferences.IsEmpty && !excluded.IsExcludedMember(member) && member switch
        {
            IPropertySymbol { SetMethod.IsInitOnly: true } => true,
            IPropertySymbol { IsRequired: true } Property => !defaults.HasDefault(Property.Type),
            IFieldSymbol { IsRequired: true } Field => !defaults.HasDefault(Field.Type),
            _ => false,
        };

    /// <summary>
    /// Gets the identifier of a constructor, followed by the names of the members of an initializer constructor.
    /// </summary>
    /// <param name="constructor">The constructor.</param>
    /// <param name="initMembers">The members of the initializer constructor, if any.</param>
    /// <returns>The identifier.</returns>
    public static string GetConstructorId(IMethodSymbol constructor, List<ISymbol> initMembers)
        => initMembers.Count == 0
            ? Identifiers.GetMemberId(constructor)
            : $"{Identifiers.GetMemberId(constructor)}/init/{string.Join(",", initMembers.Select(p => p.Name))}";

    /// <summary>
    /// Gets members in the order of their declaration, from the base classes to the created class.
    /// </summary>
    /// <param name="type">The created class.</param>
    /// <param name="members">The members.</param>
    /// <returns>The ordered members.</returns>
    public static List<ISymbol> OrderMembers(INamedTypeSymbol type, IEnumerable<ISymbol> members)
    {
        List<ISymbol> DeclarationList = [];
        HashSet<ISymbol> MemberSet = new(members.Select(p => p.OriginalDefinition), SymbolEqualityComparer.Default);

        for (INamedTypeSymbol? Current = type.OriginalDefinition; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType?.OriginalDefinition)
            DeclarationList.InsertRange(0, DeclarationRules.GetInstanceFields(Current).Select(p => p.Member));

        return [.. DeclarationList.Where(MemberSet.Contains)];
    }

    /// <summary>
    /// Gets whether a constructor has no Dafny constructor, because its class has required members without default value.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="constructor">The constructor.</param>
    /// <returns><see langword="true"/> if only initializer constructors exist; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A class whose chain has required members without default value has no Dafny constructor for a C# constructor without SetsRequiredMembers.
    /// </remarks>
    public bool NeedsInitializerConstructor(INamedTypeSymbol type, IMethodSymbol constructor)
    {
        if (constructor.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == SetsRequiredMembersName))
            return false;

        for (INamedTypeSymbol? Current = type.OriginalDefinition; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType?.OriginalDefinition)
            if (DeclarationRules.GetInstanceFields(Current).Any(p => p.IsRequired && !defaults.HasDefault(p.Type)))
                return true;

        return false;
    }

    /// <summary>
    /// Gets the initializer constructors of a class: the combinations of a C# constructor and members of object initializers that the creations of its compilation use.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The constructors and their members, in the order of their names.</returns>
    public List<(IMethodSymbol Constructor, List<ISymbol> Members)> GetInitializerConstructors(INamedTypeSymbol type)
        => GetInitializerUseTable().TryGetValue(type.OriginalDefinition, out SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>? ConstructorTable)
            ? [.. ConstructorTable.Values]
            : [];

    /// <summary>
    /// Gets whether an object initializer of the compilations gives a member to an initializer constructor, in which case its value is not a phase one fact.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is given to an initializer constructor; otherwise, <see langword="false"/>.</returns>
    public bool IsGivenToInitializerConstructor(ISymbol member)
        => GetInitializerUseTable().Values.SelectMany(p => p.Values).Any(p => p.Members.Contains(member.OriginalDefinition, SymbolEqualityComparer.Default));

    // For each class, the initializer constructors that the creations of the compilations use, by name. The creations are examined once.
    private Dictionary<INamedTypeSymbol, SortedDictionary<string, (IMethodSymbol Constructor, List<ISymbol> Members)>> GetInitializerUseTable()
    {
        if (InitializerUseTable is not null)
            return InitializerUseTable;

        InitializerUseTable = new(SymbolEqualityComparer.Default);

        foreach (SyntaxTree Tree in sources.SyntaxTrees)
        {
            SemanticModel Model = sources.GetSemanticModel(Tree);

            foreach (BaseObjectCreationExpressionSyntax Node in Tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (Node.Initializer?.IsKind(SyntaxKind.ObjectInitializerExpression) != true ||
                    Model.GetOperation(Node) is not IObjectCreationOperation { Constructor: IMethodSymbol Constructor, Initializer: IObjectOrCollectionInitializerOperation Initializer })
                {
                    continue;
                }

                // A creation of a type of another compilation of the list uses the initializer constructor of its source.
                INamedTypeSymbol Type = sources.ToSourceType(Constructor.ContainingType.OriginalDefinition);
                IMethodSymbol SourceConstructor = sources.ToSourceSymbol(Constructor.OriginalDefinition);
                List<ISymbol> MemberList = OrderMembers(Type, GetAssignedMembers(Initializer).Select(sources.ToSourceSymbol).Where(IsInitMember));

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
}
