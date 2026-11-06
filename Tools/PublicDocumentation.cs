// Removes, from the documentation files of a package, the members that are not part of the public API: the compiler documents every member that has a
// documentation comment, including internal ones. A member is kept if its type is public, and, for a member other than a type, if the type has a public or
// protected member with the same name and number of parameters.
//
// Usage: dotnet run --file PublicDocumentation.cs -- <directory>
// Each documentation file in the subdirectories of <directory>, such as lib/net10.0, is filtered in place with the assembly next to it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Xml.Linq;

if (args.Length != 1 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: PublicDocumentation <directory>");
    return 1;
}

foreach (string DocumentationPath in Directory.GetFiles(args[0], "*.xml", SearchOption.AllDirectories))
{
    string AssemblyPath = Path.ChangeExtension(DocumentationPath, ".dll");

    if (File.Exists(AssemblyPath))
        PublicDocumentation.Filter(AssemblyPath, DocumentationPath);
}

return 0;

internal static partial class PublicDocumentation
{
    public static void Filter(string assemblyPath, string documentationPath)
    {
        HashSet<string> PublicSet = GetPublicKeys(assemblyPath);
        XDocument Document = XDocument.Load(documentationPath);
        List<XElement> MemberList = Document.Root?.Element("members")?.Elements("member").ToList() ?? [];
        int RemovedCount = 0;

        foreach (XElement Member in MemberList.Where(p => !PublicSet.Contains(GetKey((string?)p.Attribute("name") ?? string.Empty))))
        {
            Member.Remove();
            RemovedCount++;
        }

        Document.Save(documentationPath);
        Console.WriteLine($"{documentationPath}: {MemberList.Count - RemovedCount} public members kept, {RemovedCount} removed.");
    }

    // The keys of the public types, T:<<type>>, and of their public and protected members, <<type>>.<<name>>/<<number of parameters>>.
    private static HashSet<string> GetPublicKeys(string assemblyPath)
    {
        using FileStream Stream = File.OpenRead(assemblyPath);
        using PEReader Reader = new(Stream);
        MetadataReader Metadata = Reader.GetMetadataReader();
        HashSet<string> PublicSet = new(StringComparer.Ordinal);

        foreach (TypeDefinitionHandle Handle in Metadata.TypeDefinitions)
        {
            TypeDefinition Type = Metadata.GetTypeDefinition(Handle);

            if (GetPublicTypeName(Metadata, Type) is not string TypeName)
                continue;

            _ = PublicSet.Add($"T:{TypeName}");

            foreach (MethodDefinition Method in Type.GetMethods().Select(Metadata.GetMethodDefinition).Where(p => IsPublic(p.Attributes)))
                _ = PublicSet.Add($"{TypeName}.{Metadata.GetString(Method.Name).Replace('.', '#')}/{GetParameterCount(Metadata, Method)}");

            foreach (FieldDefinition Field in Type.GetFields().Select(Metadata.GetFieldDefinition).Where(p => IsPublic(p.Attributes)))
                _ = PublicSet.Add($"{TypeName}.{Metadata.GetString(Field.Name)}/0");

            foreach (PropertyDefinition Property in Type.GetProperties().Select(Metadata.GetPropertyDefinition))
            {
                PropertyAccessors Accessors = Property.GetAccessors();

                foreach (MethodDefinitionHandle Accessor in new[] { Accessors.Getter, Accessors.Setter }.Where(p => !p.IsNil))
                {
                    MethodDefinition Method = Metadata.GetMethodDefinition(Accessor);
                    int Count = GetParameterCount(Metadata, Method) - (Accessor == Accessors.Setter ? 1 : 0);

                    if (IsPublic(Method.Attributes))
                        _ = PublicSet.Add($"{TypeName}.{Metadata.GetString(Property.Name)}/{Count}");
                }
            }

            foreach (EventDefinition Event in Type.GetEvents().Select(Metadata.GetEventDefinition))
            {
                if (IsPublic(Metadata.GetMethodDefinition(Event.GetAccessors().Adder).Attributes))
                    _ = PublicSet.Add($"{TypeName}.{Metadata.GetString(Event.Name)}/0");
            }
        }

        return PublicSet;
    }

    // The full name of a type with '.' between nested types, as in documentation IDs, or null if the type or one of its declaring types is not visible outside
    // the assembly.
    private static string? GetPublicTypeName(MetadataReader metadata, TypeDefinition type)
    {
        TypeAttributes Visibility = type.Attributes & TypeAttributes.VisibilityMask;
        bool IsVisible = Visibility is TypeAttributes.Public or TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem;
        string Name = metadata.GetString(type.Name);

        if (!IsVisible)
            return null;

        if (type.GetDeclaringType().IsNil)
        {
            string Namespace = metadata.GetString(type.Namespace);
            return Namespace.Length > 0 ? $"{Namespace}.{Name}" : Name;
        }

        return GetPublicTypeName(metadata, metadata.GetTypeDefinition(type.GetDeclaringType())) is string DeclaringName ? $"{DeclaringName}.{Name}" : null;
    }

    private static bool IsPublic(MethodAttributes attributes)
        => (attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem;

    private static bool IsPublic(FieldAttributes attributes)
        => (attributes & FieldAttributes.FieldAccessMask) is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem;

    private static int GetParameterCount(MetadataReader metadata, MethodDefinition method)
        => method.GetParameters().Select(metadata.GetParameter).Count(p => p.SequenceNumber > 0);

    // The key of a documentation ID: the ID itself for a type, and otherwise <<type>>.<<name>>/<<number of parameters>>, where the name has no generic arity
    // and no return type, which conversion operators add after '~'.
    private static string GetKey(string id)
    {
        if (id.StartsWith("T:", StringComparison.Ordinal) || id.Length < 2)
            return id;

        string Name = id[2..];
        int Open = Name.IndexOf('(', StringComparison.Ordinal);
        string Parameters = Open < 0 ? string.Empty : Name[(Open + 1)..Name.LastIndexOf(')')];
        string Prefix = Open < 0 ? Name : Name[..Open];
        int Tilde = Prefix.IndexOf('~', StringComparison.Ordinal);

        Prefix = Tilde < 0 ? Prefix : Prefix[..Tilde];

        int Dot = Prefix.LastIndexOf('.');
        string Member = GenericArityRegex().Replace(Prefix[(Dot + 1)..], string.Empty);

        return $"{Prefix[..Dot]}.{Member}/{CountParameters(Parameters)}";
    }

    // The number of parameters in a parameter list, whose types can contain commas between braces, brackets or parentheses.
    private static int CountParameters(string parameters)
    {
        int Count = parameters.Length == 0 ? 0 : 1;
        int Depth = 0;

        foreach (char c in parameters)
        {
            Depth += c switch { '{' or '[' or '(' => 1, '}' or ']' or ')' => -1, _ => 0 };

            if (c == ',' && Depth == 0)
                Count++;
        }

        return Count;
    }

    [GeneratedRegex("``[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex GenericArityRegex();
}
