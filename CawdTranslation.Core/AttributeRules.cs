namespace CSharpV.Cawd.Translation.Core;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

/// <summary>
/// Applies the rules of the Attributes section of the specification: the attributes that are ignored, by the full name of their class.
/// </summary>
internal static class AttributeRules
{
    /// <summary>
    /// The full name of the attribute that marks an embedded type.
    /// </summary>
    public const string EmbeddedAttributeName = "Microsoft.CodeAnalysis.EmbeddedAttribute";

    private const string FlagsAttributeName = "System.FlagsAttribute";

    private static readonly ImmutableHashSet<string> IgnoredNameSet =
    [
        "System.Diagnostics.DebuggerDisplayAttribute",
        "System.Diagnostics.DebuggerBrowsableAttribute",
        "System.Diagnostics.DebuggerStepThroughAttribute",
        "System.Diagnostics.DebuggerHiddenAttribute",
        "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute",
        "System.ObsoleteAttribute",
        "System.Diagnostics.CodeAnalysis.SuppressMessageAttribute",
        "System.CodeDom.Compiler.GeneratedCodeAttribute",
        "System.ComponentModel.EditorBrowsableAttribute",
        EmbeddedAttributeName,
        "System.Diagnostics.CodeAnalysis.NotNullAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.AllowNullAttribute",
        "System.Diagnostics.CodeAnalysis.DisallowNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullIfNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnIfAttribute",
        "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute",
        "Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzerAttribute",
        "Microsoft.CodeAnalysis.CodeFixes.ExportCodeFixProviderAttribute",
        "System.Composition.SharedAttribute",
    ];

    private static readonly ImmutableHashSet<string> IgnoredNamespaceSet =
    [
        "System.Text.Json.Serialization",
        "System.ComponentModel.DataAnnotations",
        "McMaster.Extensions.CommandLineUtils",
        "NUnit.Framework",
        "Microsoft.VisualStudio.TestTools.UnitTesting",
        "Xunit",
    ];

    private static readonly ImmutableHashSet<string> CallerInformationNameSet =
    [
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",
        "System.Runtime.CompilerServices.CallerMemberNameAttribute",
        "System.Runtime.CompilerServices.CallerFilePathAttribute",
        "System.Runtime.CompilerServices.CallerLineNumberAttribute",
    ];

    /// <summary>
    /// Gets the full name of a type, its namespace followed by its metadata name, through its containing types.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The full name, such as <c>System.FlagsAttribute</c>.</returns>
    public static string GetFullName(INamedTypeSymbol type)
    {
        string Container = type.ContainingType is INamedTypeSymbol ContainingType
            ? GetFullName(ContainingType)
            : type.ContainingNamespace is { IsGlobalNamespace: false } Namespace ? Namespace.ToDisplayString() : string.Empty;

        return Container.Length > 0 ? $"{Container}.{type.MetadataName}" : type.MetadataName;
    }

    /// <summary>
    /// Gets whether an attribute is ignored on a target.
    /// </summary>
    /// <param name="attributeClass">The class of the attribute.</param>
    /// <param name="target">What the attribute applies to.</param>
    /// <returns><see langword="true"/> if the attribute is ignored; otherwise, <see langword="false"/>, and the attribute is not supported.</returns>
    public static bool IsIgnored(INamedTypeSymbol attributeClass, AttributeTarget target)
    {
        string FullName = GetFullName(attributeClass);

        return IgnoredNameSet.Contains(FullName) ||
               IgnoredNamespaceSet.Contains(attributeClass.ContainingNamespace.ToDisplayString()) ||
               (target == AttributeTarget.Enum && FullName == FlagsAttributeName) ||
               (target == AttributeTarget.Parameter && CallerInformationNameSet.Contains(FullName));
    }
}
