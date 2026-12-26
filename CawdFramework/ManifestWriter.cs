namespace CSharpV.Cawd.Framework;

using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using CSharpV.Cawd.Translation.Core;

/// <summary>
/// Writes the framework manifest in UTF-8 without byte order mark, indented with 2 spaces, with Windows line endings (see the Framework Manifest and Output Files
/// sections of the specification).
/// </summary>
internal static class ManifestWriter
{
    /// <summary>
    /// Writes a manifest.
    /// </summary>
    /// <param name="manifest">The manifest, whose arrays are sorted.</param>
    /// <returns>The bytes of the file.</returns>
    public static byte[] Write(FrameworkManifest manifest)
    {
        using MemoryStream Stream = new();

        // The relaxed encoder keeps the backquotes and braces of documentation comment IDs readable.
        JsonWriterOptions Options = new() { Indented = true, IndentSize = 2, NewLine = "\r\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        using (Utf8JsonWriter Writer = new(Stream, Options))
            WriteRoot(Writer, manifest);

        Stream.WriteByte((byte)'\r');
        Stream.WriteByte((byte)'\n');
        return Stream.ToArray();
    }

    private static void WriteRoot(Utf8JsonWriter writer, FrameworkManifest manifest)
    {
        writer.WriteStartObject();
        writer.WriteString("CatalogVersion", manifest.CatalogVersion);
        writer.WriteString("ReferencePackVersion", manifest.ReferencePackVersion);
        WriteStringArray(writer, "RuntimeAssemblies", manifest.RuntimeAssemblies);
        writer.WriteStartArray("ExternalAssemblies");

        foreach (ManifestExternalAssembly External in manifest.ExternalAssemblies)
        {
            writer.WriteStartObject();
            writer.WriteString("Name", External.Name);
            WriteStringArray(writer, "Versions", [.. External.Versions.Select(p => p.ToString())]);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("Assemblies");

        foreach (ManifestAssembly Assembly in manifest.Assemblies)
        {
            writer.WriteStartObject();
            writer.WriteString("Name", Assembly.Name);

            if (Assembly.ContractVersion is null)
                writer.WriteNull("ContractVersion");
            else
                writer.WriteString("ContractVersion", Assembly.ContractVersion.ToString(4));

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("Types");

        foreach (ManifestType Type in manifest.Types)
            WriteType(writer, Type);

        writer.WriteEndArray();
        writer.WriteStartArray("Functions");

        foreach (ManifestFunction Function in manifest.Functions)
        {
            writer.WriteStartObject();
            writer.WriteString("Id", Function.Id);
            writer.WriteBoolean("ReadsNoState", Function.ReadsNoState);
            writer.WriteBoolean("HasBody", Function.HasBody);
            writer.WriteBoolean("HasPrecondition", Function.HasPrecondition);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("MemberClauses");

        foreach (ManifestMemberClauses Member in manifest.MemberClauses)
        {
            writer.WriteStartObject();
            writer.WriteString("Id", Member.Id);
            WriteStringArray(writer, "Clauses", Member.Clauses);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WriteStringArray(writer, "ExcludedMethods", manifest.ExcludedMethods);
        writer.WriteEndObject();
    }

    private static void WriteType(Utf8JsonWriter writer, ManifestType type)
    {
        writer.WriteStartObject();
        writer.WriteString("Id", type.Id);
        writer.WriteString("Assembly", type.Assembly);

        if (type.BaseClass is null)
            writer.WriteNull("BaseClass");
        else
            writer.WriteString("BaseClass", type.BaseClass);

        WriteStringArray(writer, "Interfaces", type.Interfaces);
        writer.WriteBoolean("IsCollection", type.IsCollection);
        writer.WriteBoolean("ElementsReadsNoState", type.ElementsReadsNoState);
        writer.WriteBoolean("IsDerivable", type.IsDerivable);
        writer.WriteBoolean("IsModeled", type.IsModeled);
        writer.WriteBoolean("HasDefault", type.HasDefault);
        writer.WriteEndObject();
    }

    private static void WriteStringArray(Utf8JsonWriter writer, string name, ImmutableArray<string> items)
    {
        writer.WriteStartArray(name);

        foreach (string Item in items)
            writer.WriteStringValue(Item);

        writer.WriteEndArray();
    }
}
