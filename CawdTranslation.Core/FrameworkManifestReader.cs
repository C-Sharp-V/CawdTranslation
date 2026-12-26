namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text.Json;

/// <summary>
/// Reads the framework manifest.
/// </summary>
internal static class FrameworkManifestReader
{
    /// <summary>
    /// Reads a framework manifest.
    /// </summary>
    /// <param name="stream">The stream that holds the manifest, in UTF-8.</param>
    /// <returns>The content of the manifest.</returns>
    /// <exception cref="InvalidDataException">The manifest is not valid JSON, a property is missing or unknown, a value has the wrong type, a type, a function, a member with clauses, an assembly or an external assembly is listed twice, or the assembly of a type is not listed.</exception>
    public static FrameworkManifest Read(Stream stream)
    {
        using JsonDocument Document = Parse(stream);
        ManifestObject Root = ManifestObject.From(Document.RootElement, "$");

        FrameworkManifest Manifest = new(Root.GetString("CatalogVersion"),
                                         Root.GetString("ReferencePackVersion"),
                                         Root.GetStringArray("RuntimeAssemblies"),
                                         Root.GetObjectArray("ExternalAssemblies", ReadExternalAssembly),
                                         Root.GetObjectArray("Assemblies", ReadAssembly),
                                         Root.GetObjectArray("Types", ReadType),
                                         Root.GetObjectArray("Functions", ReadFunction),
                                         Root.GetObjectArray("MemberClauses", ReadMemberClauses),
                                         Root.GetStringArray("ExcludedMethods"));

        Root.CheckNoOtherProperty();
        CheckManifest(Manifest);

        return Manifest;
    }

    private static JsonDocument Parse(Stream stream)
    {
        try
        {
            return JsonDocument.Parse(stream);
        }
        catch (JsonException args)
        {
            throw new InvalidDataException($"The framework manifest is not valid JSON: {args.Message}", args);
        }
    }

    /// <summary>
    /// Reads an external assembly of a framework manifest or of a manifest source: its name, and the versions that the declarations of its types are valid for.
    /// </summary>
    /// <param name="reader">The reader of the object of the assembly.</param>
    /// <returns>The external assembly.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">A property is missing, or a value has the wrong type.</exception>
    public static ManifestExternalAssembly ReadExternalAssembly(ManifestObject reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        return new(reader.GetString("Name"), reader.GetVersionArray("Versions"));
    }

    private static ManifestAssembly ReadAssembly(ManifestObject reader)
        => new(reader.GetString("Name"), reader.GetNullableVersion("ContractVersion"));

    private static ManifestType ReadType(ManifestObject reader)
        => new(reader.GetString("Id"),
               reader.GetString("Assembly"),
               reader.GetNullableString("BaseClass"),
               reader.GetStringArray("Interfaces"),
               reader.GetBoolean("IsCollection"),
               reader.GetBoolean("ElementsReadsNoState"),
               reader.GetBoolean("IsDerivable"),
               reader.GetBoolean("IsModeled"),
               reader.GetBoolean("HasDefault"));

    private static ManifestFunction ReadFunction(ManifestObject reader)
        => new(reader.GetString("Id"), reader.GetBoolean("ReadsNoState"), reader.GetBoolean("HasBody")) { HasPrecondition = reader.GetBoolean("HasPrecondition") };

    private static ManifestMemberClauses ReadMemberClauses(ManifestObject reader)
        => new(reader.GetString("Id"), reader.GetStringArray("Clauses"));

    private static void CheckManifest(FrameworkManifest manifest)
    {
        HashSet<string> AssemblyNameSet = GetUniqueSet(manifest.Assemblies, p => p.Name, "assembly", StringComparer.OrdinalIgnoreCase);
        _ = GetUniqueSet(manifest.ExternalAssemblies, p => p.Name, "external assembly", StringComparer.OrdinalIgnoreCase);
        _ = GetUniqueSet(manifest.Types, p => p.Id, "type", StringComparer.Ordinal);
        _ = GetUniqueSet(manifest.Functions, p => p.Id, "function", StringComparer.Ordinal);
        _ = GetUniqueSet(manifest.MemberClauses, p => p.Id, "member with clauses", StringComparer.Ordinal);

        foreach (ManifestType Type in manifest.Types)
            if (!AssemblyNameSet.Contains(Type.Assembly))
                throw new InvalidDataException($"The assembly {Type.Assembly} of the type {Type.Id} is not in the Assemblies of the framework manifest.");
    }

    private static HashSet<string> GetUniqueSet<T>(ImmutableArray<T> items, Func<T, string> getKey, string kind, StringComparer comparer)
    {
        HashSet<string> KeySet = new(comparer);

        foreach (T Item in items)
            if (!KeySet.Add(getKey(Item)))
                throw new InvalidDataException($"The framework manifest lists the {kind} {getKey(Item)} twice.");

        return KeySet;
    }
}
