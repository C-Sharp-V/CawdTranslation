namespace CSharpV.Cawd.Framework;

using System.IO;
using System.Text.Json;
using CSharpV.Cawd.Translation.Core;

/// <summary>
/// Reads the manifest source, which has the format of the framework manifest without the members that the builder computes (see the Manifest Source section of
/// the specification).
/// </summary>
internal static class ManifestSourceReader
{
    /// <summary>
    /// Reads a manifest source.
    /// </summary>
    /// <param name="text">The JSON text.</param>
    /// <returns>The content of the manifest source.</returns>
    /// <exception cref="BuilderException">The text is not valid JSON, a property is missing or unknown, or a value has the wrong type.</exception>
    public static ManifestSource Read(string text)
    {
        try
        {
            using JsonDocument Document = JsonDocument.Parse(text);
            ManifestObject Root = ManifestObject.From(Document.RootElement, "$");
            ManifestSource Source = new(Root.GetObjectArray("ExternalAssemblies", FrameworkManifestReader.ReadExternalAssembly),
                                        Root.GetObjectArray("Types", ReadType),
                                        Root.GetObjectArray("Functions", ReadFunction),
                                        Root.GetObjectArray("AcceptedTypes", ReadAcceptedType));

            Root.CheckNoOtherProperty();
            return Source;
        }
        catch (JsonException args)
        {
            throw new BuilderException($"The manifest source is not valid: {args.Message}", args);
        }
        catch (InvalidDataException args)
        {
            throw new BuilderException($"The manifest source is not valid: {args.Message}", args);
        }
    }

    private static ManifestType ReadType(ManifestObject reader)
        => new(reader.GetString("Id"),
               Assembly: string.Empty,
               reader.GetNullableString("BaseClass"),
               reader.GetStringArray("Interfaces"),
               reader.GetBoolean("IsCollection"),
               reader.GetBoolean("ElementsReadsNoState"),
               reader.GetBoolean("IsDerivable"),
               reader.GetBoolean("IsModeled"),
               reader.GetBoolean("HasDefault"));

    private static ManifestFunction ReadFunction(ManifestObject reader)
        => new(reader.GetString("Id"), reader.GetBoolean("ReadsNoState"), HasBody: false);

    private static AcceptedType ReadAcceptedType(ManifestObject reader)
        => new(reader.GetString("Id"), reader.GetString("Reason"));
}
