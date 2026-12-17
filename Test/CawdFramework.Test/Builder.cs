namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using CSharpV.Cawd.Translation.Core;

internal static class Builder
{
    public const string EmptySource = """{"ExternalAssemblies":[],"Types":[],"Functions":[],"AcceptedTypes":[]}""";

    public static string ReferencePackVersion { get; } = typeof(BuilderInputs).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(p => p.Key == "ReferencePackVersion").Value ?? string.Empty;

    public static string ReferenceDirectory { get; } = Program.GetReferenceDirectory(ReferencePackVersion);

    public static string MpfrDotNetPath { get; } = Program.GetMpfrDotNetPath(typeof(BuilderInputs).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(p => p.Key == "MpfrDotNetVersion").Value ?? string.Empty);

    // The declarations with a fixed name that the generated declarations use: the integer types, the floating-point types, without their constraints, and the
    // outcome of a method that can throw.
    public static DafnyModel Prelude { get; } = new("Test/Prelude.dfy", $"""
        newtype int8 = x: int | -0x80 <= x < 0x80
        newtype uint8 = x: int | 0 <= x < 0x100
        newtype int16 = x: int | -0x8000 <= x < 0x8000
        newtype uint16 = x: int | 0 <= x < 0x1_0000
        newtype int32 = x: int | -0x8000_0000 <= x < 0x8000_0000
        newtype uint32 = x: int | 0 <= x < 0x1_0000_0000
        newtype int64 = x: int | -0x8000_0000_0000_0000 <= x < 0x8000_0000_0000_0000
        newtype uint64 = x: int | 0 <= x < 0x1_0000_0000_0000_0000
        newtype char16 = x: int | 0 <= x < 0x1_0000
        datatype FloatValue = Finite(v: real) | PosInf | NegInf | NaN
        type float32 = FloatValue
        type float64 = FloatValue
        datatype Nullable<T> = NoValue | HasValue(Value: T)
        datatype Outcome<T> = Normal(value: T) | Thrown(exception: {GetName(IdentifierKind.Trait, "T:System.Exception")})
        """);

    public static T CreateNull<T>()
        where T : class
        => null!;

    public static string GetName(IdentifierKind kind, string fullIdentifier)
    {
        using NameTable Table = new();
        return Table.GetName(kind, fullIdentifier);
    }

    public static BuilderInputs CreateInputs(string source, string outputDirectory, params ImmutableArray<DafnyModel> models)
        => new(source, models.IsEmpty ? [Prelude] : models, ReferenceDirectory, ReferencePackVersion, ExternalAssemblyPaths: [], CatalogVersion: "1.2.3", DafnyCommand: "dafny", outputDirectory);

    public static BuilderExitCode Run(BuilderInputs inputs, out string messages)
    {
        using StringWriter Error = new();
        BuilderExitCode ExitCode = new FrameworkBuilder(inputs, Error).Run();

        messages = Error.ToString();
        return ExitCode;
    }

    public static string CreateTemporaryDirectory()
    {
        string Directory = Path.Combine(Path.GetTempPath(), $"cawd-builder-{Guid.NewGuid():N}");
        _ = System.IO.Directory.CreateDirectory(Directory);
        return Directory;
    }
}
