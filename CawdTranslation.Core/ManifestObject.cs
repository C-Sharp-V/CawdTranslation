namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text.Json;

/// <summary>
/// Reads the properties of a JSON object of the framework manifest, and rejects missing properties, unknown properties and values of the wrong type.
/// </summary>
/// <param name="element">The JSON object.</param>
/// <param name="path">The path of the object in the manifest, such as <c>$.Types[0]</c>.</param>
internal class ManifestObject(JsonElement element, string path)
{
    private readonly HashSet<string> ReadNameSet = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a reader for a JSON value that must be an object.
    /// </summary>
    /// <param name="element">The JSON value.</param>
    /// <param name="path">The path of the value in the manifest.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="InvalidDataException">The value is not an object.</exception>
    public static ManifestObject From(JsonElement element, string path)
        => element.ValueKind == JsonValueKind.Object ? new(element, path) : throw WrongType(path, "an object");

    /// <summary>
    /// Reads a property whose value is a string.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The property is missing, or its value is not a string.</exception>
    public string GetString(string name)
        => ReadString(Get(name), $"{path}.{name}", "a string");

    /// <summary>
    /// Reads a property whose value is a string or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The property is missing, or its value is neither a string nor <see langword="null"/>.</exception>
    public string? GetNullableString(string name)
    {
        JsonElement Value = Get(name);

        return Value.ValueKind == JsonValueKind.Null ? null : ReadString(Value, $"{path}.{name}", "a string or null");
    }

    /// <summary>
    /// Reads a property whose value is a Boolean.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The property is missing, or its value is not a Boolean.</exception>
    public bool GetBoolean(string name)
    {
        JsonValueKind Kind = Get(name).ValueKind;

        return Kind is JsonValueKind.True or JsonValueKind.False
            ? Kind == JsonValueKind.True
            : throw WrongType($"{path}.{name}", "a Boolean");
    }

    /// <summary>
    /// Reads a property whose value is a version in a string, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The property is missing, or its value is neither a version nor <see langword="null"/>.</exception>
    public Version? GetNullableVersion(string name)
    {
        string? Text = GetNullableString(name);

        return Text is null
            ? null
            : Version.TryParse(Text, out Version? Result) ? Result : throw WrongType($"{path}.{name}", "a version or null");
    }

    /// <summary>
    /// Reads a property whose value is an array of strings.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The strings.</returns>
    /// <exception cref="InvalidDataException">The property is missing, its value is not an array, or one of its elements is not a string.</exception>
    public ImmutableArray<string> GetStringArray(string name)
        => GetArray(name, (element, elementPath) => ReadString(element, elementPath, "a string"));

    /// <summary>
    /// Reads a property whose value is an array of versions in strings.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>The versions.</returns>
    /// <exception cref="InvalidDataException">The property is missing, its value is not an array, or one of its elements is not a version in a string.</exception>
    public ImmutableArray<Version> GetVersionArray(string name)
        => GetArray(name, (element, elementPath) => Version.TryParse(ReadString(element, elementPath, "a version"), out Version? Result) ? Result : throw WrongType(elementPath, "a version"));

    /// <summary>
    /// Reads a property whose value is an array of objects.
    /// </summary>
    /// <typeparam name="T">The type of the items read from the objects.</typeparam>
    /// <param name="name">The name of the property.</param>
    /// <param name="readItem">The method that reads an item from the reader of an object.</param>
    /// <returns>The items.</returns>
    /// <exception cref="InvalidDataException">The property is missing, its value is not an array, or one of its elements is not an object that <paramref name="readItem"/> can read.</exception>
    public ImmutableArray<T> GetObjectArray<T>(string name, Func<ManifestObject, T> readItem)
        => GetArray(name, (element, elementPath) => ReadObject(element, elementPath, readItem));

    /// <summary>
    /// Checks that the object has no property other than those that were read.
    /// </summary>
    /// <exception cref="InvalidDataException">The object has a property that was not read.</exception>
    public void CheckNoOtherProperty()
    {
        foreach (JsonProperty Property in element.EnumerateObject())
            if (!ReadNameSet.Contains(Property.Name))
                throw new InvalidDataException($"The framework manifest has an unknown property {path}.{Property.Name}.");
    }

    private static T ReadObject<T>(JsonElement element, string elementPath, Func<ManifestObject, T> readItem)
    {
        ManifestObject Reader = From(element, elementPath);
        T Item = readItem(Reader);

        Reader.CheckNoOtherProperty();
        return Item;
    }

    private static string ReadString(JsonElement element, string elementPath, string expectedKind)
        => element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : throw WrongType(elementPath, expectedKind);

    private static InvalidDataException WrongType(string valuePath, string kind)
        => new($"The value of {valuePath} in the framework manifest is not {kind}.");

    private JsonElement Get(string name)
    {
        _ = ReadNameSet.Add(name);

        return element.TryGetProperty(name, out JsonElement Value)
            ? Value
            : throw new InvalidDataException($"The framework manifest has no property {path}.{name}.");
    }

    private ImmutableArray<T> GetArray<T>(string name, Func<JsonElement, string, T> readElement)
    {
        JsonElement Value = Get(name);
        string ArrayPath = $"{path}.{name}";

        if (Value.ValueKind != JsonValueKind.Array)
            throw WrongType(ArrayPath, "an array");

        ImmutableArray<T>.Builder Builder = ImmutableArray.CreateBuilder<T>();
        int Index = 0;

        foreach (JsonElement Element in Value.EnumerateArray())
            Builder.Add(readElement(Element, $"{ArrayPath}[{Index++}]"));

        return Builder.ToImmutable();
    }
}
