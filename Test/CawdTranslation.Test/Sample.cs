namespace CSharpV.Cawd.Translation.Test;

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

internal static class Sample
{
    public const string AssemblyName = "Sample.Assembly";

    // A null literal is reported by the analyzers, as dead code or as a null passed to a non-nullable parameter; a null of unknown origin is not.
    public static T CreateNull<T>()
        where T : class
    {
        T[] Holder = new T[1];
        return Holder[0];
    }

    public static CSharpCompilation CreateCompilation(string assemblyName = AssemblyName, string source = "", bool isLinqReferenced = false)
    {
        string CoreLibraryPath = typeof(object).Assembly.Location;
        MetadataReference CoreLibrary = MetadataReference.CreateFromFile(CoreLibraryPath);
        SyntaxTree Tree = CSharpSyntaxTree.ParseText(source);

        // System.Linq refers to the types of the core library through the System.Runtime facade, and to List<T> in System.Collections.
        MetadataReference[] ReferenceList = isLinqReferenced
            ? [CoreLibrary, MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location), MetadataReference.CreateFromFile(typeof(System.Collections.Immutable.ImmutableArray).Assembly.Location), MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(CoreLibraryPath) ?? string.Empty, "System.Runtime.dll")), MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(CoreLibraryPath) ?? string.Empty, "System.Collections.dll"))]
            : [CoreLibrary];

        return CSharpCompilation.Create(assemblyName, [Tree], ReferenceList, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    // A compilation for netstandard2.1, whose reference assembly is in the packs of the .NET SDK that runs the tests. It doesn't have the throw helpers of the
    // argument exceptions, which a compilation can declare as guard polyfills.
    public static CSharpCompilation CreateNetStandardCompilation(string source)
    {
        string DotnetRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location) ?? string.Empty, "..", "..", ".."));
        string NetStandardPath = Path.Combine(DotnetRoot, "packs", "NETStandard.Library.Ref", "2.1.0", "ref", "netstandard2.1", "netstandard.dll");
        SyntaxTree Tree = CSharpSyntaxTree.ParseText(source);

        return CSharpCompilation.Create(AssemblyName, [Tree], [MetadataReference.CreateFromFile(NetStandardPath)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    // A compilation for .NET, with the reference assemblies of the reference pack, which the contract catalog knows, as a project for .NET sees the .NET types.
    public static CSharpCompilation CreateNetCompilation(string source)
    {
        string ReferenceDirectory = typeof(Sample).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(p => p.Key == "ReferenceDirectory").Value ?? string.Empty;
        SyntaxTree Tree = CSharpSyntaxTree.ParseText(source);

        return CSharpCompilation.Create(AssemblyName, [Tree], Directory.GetFiles(ReferenceDirectory, "*.dll").Select(p => MetadataReference.CreateFromFile(p)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    // A compilation reference gives the referenced types as source symbols; a reference to the emitted image gives metadata symbols, as for a package.
    public static MetadataReference CreateImageReference(Compilation compilation)
    {
        using MemoryStream Stream = new();
        EmitResult Result = compilation.Emit(Stream);

        return Result.Success
            ? MetadataReference.CreateFromImage(Stream.ToArray())
            : throw new InvalidOperationException($"The compilation of {compilation.AssemblyName} failed: {Result.Diagnostics.FirstOrDefault()}");
    }
}
