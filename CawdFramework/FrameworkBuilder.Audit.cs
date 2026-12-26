namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <content>
/// Writes the audit report: the .NET types left to the contract catalog that the framework would declare better (see the Audit Report section of the
/// specification).
/// </content>
internal sealed partial class FrameworkBuilder
{
    private const string AuditFileName = "CawdFramework-Audit.md";
    private const string LineEnd = "\r\n";

    /// <summary>
    /// Creates the audit report of the .NET types that the framework doesn't declare, and that the translation library resolves as external types, or would
    /// resolve as external types if they were not ref structs.
    /// </summary>
    /// <param name="framework">The description of the framework, with the exception classes.</param>
    /// <param name="references">The compilation that references the reference assemblies.</param>
    /// <param name="acceptedTypes">The documentation comment IDs of the types accepted as left to the contract catalog, which are not flagged.</param>
    /// <param name="untranslatedConditions">The lines of the conditions of the contract catalog that give no clause, each beginning with the member.</param>
    /// <param name="referencePackVersion">The version of the reference pack.</param>
    /// <param name="catalogVersion">The version of the contract catalog package.</param>
    /// <returns>The text of the report, with Windows line endings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="framework"/>, <paramref name="references"/>, <paramref name="acceptedTypes"/> or <paramref name="untranslatedConditions"/> is
    /// <see langword="null"/>.</exception>
    public static string CreateAuditReport(FrameworkDescription framework, Compilation references, IEnumerable<string> acceptedTypes, IEnumerable<string> untranslatedConditions, string referencePackVersion, string catalogVersion)
    {
        ArgumentNullException.ThrowIfNull(framework);
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(acceptedTypes);
        ArgumentNullException.ThrowIfNull(untranslatedConditions);

        HashSet<string> AcceptedSet = new(acceptedTypes, StringComparer.Ordinal);

        // The session doesn't build the framework, so that the .NET assemblies can be external, as when the translation library translates code.
        using TranslationSession Session = new(new TranslatorOptions(), framework, []);
        List<INamedTypeSymbol> AuditedList = [.. GetPublicTypes(references).Where(p => framework.IsRuntimeAssembly(p.ContainingAssembly.Identity.Name) && p.TypeKind != TypeKind.Delegate && Session.Externals.IsOfExternalAssembly(p)).OrderBy(GetId, StringComparer.Ordinal)];
        List<INamedTypeSymbol> ReviewedList = [.. AuditedList.Where(p => !AcceptedSet.Contains(GetId(p)))];
        HashSet<string> FlaggableAcceptedSet = [.. AuditedList.Where(IsFlaggable).Select(GetId).Where(AcceptedSet.Contains)];
        List<string> NotFlaggedList = [.. AcceptedSet.Where(p => !FlaggableAcceptedSet.Contains(p)).Order(StringComparer.Ordinal)];
        StringBuilder Report = new();

        AppendLine(Report, "# CAWD Framework Audit");
        AppendLine(Report, string.Empty);
        AppendLine(Report, $"Reference pack: {referencePackVersion}");
        AppendLine(Report, $"Contract catalog: {catalogVersion}");
        AppendLine(Report, $"Audited types: {ToText(AuditedList.Count)}");
        AppendLine(Report, $"Accepted types: {ToText(AuditedList.Count - ReviewedList.Count)}");
        AppendLine(Report, $"Flagged types: {ToText(ReviewedList.Count(IsFlaggable))}");
        AppendSection(Report, "Collections", [.. ReviewedList.Where(IsCollectionCandidate)]);
        AppendSection(Report, "Derivable Classes", [.. ReviewedList.Where(IsDerivableCandidate)]);
        AppendSection(Report, "Readonly Structures", [.. ReviewedList.Where(IsStructureCandidate)]);
        AppendSection(Report, "Ref Structs", [.. ReviewedList.Where(p => p.IsRefLikeType)]);
        AppendIdSection(Report, "Accepted Types Not Flagged", NotFlaggedList);
        AppendLines(Report, "Conditions Not Translated", [.. untranslatedConditions]);

        return Report.ToString();
    }

    private static List<INamedTypeSymbol> GetPublicTypes(Compilation references)
    {
        List<INamedTypeSymbol> TypeList = [];

        foreach (IAssemblySymbol Assembly in references.SourceModule.ReferencedAssemblySymbols)
            AddPublicTypes(Assembly.GlobalNamespace, TypeList);

        return TypeList;
    }

    private static void AddPublicTypes(INamespaceOrTypeSymbol container, List<INamedTypeSymbol> typeList)
    {
        if (container is INamespaceSymbol Namespace)
        {
            foreach (INamespaceSymbol Child in Namespace.GetNamespaceMembers())
                AddPublicTypes(Child, typeList);
        }

        foreach (INamedTypeSymbol Type in container.GetTypeMembers().Where(p => p.DeclaredAccessibility == Accessibility.Public))
        {
            typeList.Add(Type);
            AddPublicTypes(Type, typeList);
        }
    }

    private static bool IsCollectionCandidate(INamedTypeSymbol type)
        => !type.IsRefLikeType && type.AllInterfaces.Any(p => p.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

    private static bool IsDerivableCandidate(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Class && type.IsAbstract && !type.IsStatic &&
           type.InstanceConstructors.Any(p => p.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal);

    private static bool IsStructureCandidate(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Struct && type.IsReadOnly && !type.IsRefLikeType;

    private static bool IsFlaggable(INamedTypeSymbol type)
        => IsCollectionCandidate(type) || IsDerivableCandidate(type) || IsStructureCandidate(type) || type.IsRefLikeType;

    private static void AppendSection(StringBuilder builder, string title, List<INamedTypeSymbol> typeList)
        => AppendLines(builder, title, [.. typeList.Select(p => $"- `` {GetId(p)} `` ({p.ContainingAssembly.Identity.Name})")]);

    private static void AppendIdSection(StringBuilder builder, string title, List<string> idList)
        => AppendLines(builder, title, [.. idList.Select(p => $"- `` {p} ``")]);

    private static void AppendLines(StringBuilder builder, string title, List<string> lineList)
    {
        AppendLine(builder, string.Empty);
        AppendLine(builder, $"## {title} ({ToText(lineList.Count)})");
        AppendLine(builder, string.Empty);

        if (lineList.Count == 0)
            AppendLine(builder, "None.");

        foreach (string Line in lineList)
            AppendLine(builder, Line);
    }

    private static void AppendLine(StringBuilder builder, string line)
        => builder.Append(line).Append(LineEnd);

    private static string GetId(INamedTypeSymbol type)
        => type.GetDocumentationCommentId() ?? type.ToDisplayString();

    private static string ToText(int count)
        => count.ToString(CultureInfo.InvariantCulture);
}
