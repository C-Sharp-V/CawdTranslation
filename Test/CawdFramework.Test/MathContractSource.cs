namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using CSharpV.Contracts.Catalog;
using CSharpV.Models;

// Writes a C# program that calls the methods of System.Math and System.MathF with many arguments, and evaluates the conditions of their contracts in the
// catalog: the text of a condition is compiled unchanged.
internal static class MathContractSource
{
    private const int TableSize = 30;
    private const int RandomCallCount = 20000;

    // The values of each type: the first ones are the special values, which are also combined with each other.
    private const string Support = """
        public static class Values
        {
            private static readonly System.Random Source = new(4242);

            public static readonly System.Double[] OfDouble =
            [
                0, -0.0, 1, -1, 0.5, -0.5, 2, -2, 3, -3, 10, 709.78, 710, -746, System.Math.PI, 1e-300, -1e-300, 1e300, -1e300, double.Epsilon, -double.Epsilon, double.MaxValue, double.MinValue,
                double.PositiveInfinity, double.NegativeInfinity, double.NaN, 1.0000000000000002, 0.9999999999999999, 1e22, 2.675, .. Enumerate(i => System.BitConverter.Int64BitsToDouble(NextInteger())),
                .. Enumerate(i => (Source.NextDouble() * 2) - 1), .. Enumerate(i => ((Source.NextDouble() * 2) - 1) * 800),
            ];

            public static readonly System.Single[] OfSingle =
            [
                0, -0.0f, 1, -1, 0.5f, -0.5f, 2, -2, 3, -3, 10, 88.7f, 89, -104, System.MathF.PI, 1e-40f, -1e-40f, 1e38f, -1e38f, float.Epsilon, -float.Epsilon, float.MaxValue, float.MinValue,
                float.PositiveInfinity, float.NegativeInfinity, float.NaN, 1.0000001f, 0.99999994f, 1e10f, 2.675f, .. Enumerate(i => System.BitConverter.Int32BitsToSingle(unchecked((int)NextInteger()))),
                .. Enumerate(i => (Source.NextSingle() * 2) - 1), .. Enumerate(i => ((Source.NextSingle() * 2) - 1) * 90),
            ];

            public static readonly System.Decimal[] OfDecimal = [0, 1, -1, 0.5m, 2.5m, 1.10m, 1.1m, -3, decimal.MaxValue, decimal.MinValue];
            public static readonly System.MidpointRounding[] OfMidpointRounding = System.Enum.GetValues<System.MidpointRounding>();
            public static readonly System.SByte[] OfSByte = GetIntegers<sbyte>();
            public static readonly System.Byte[] OfByte = GetIntegers<byte>();
            public static readonly System.Int16[] OfInt16 = GetIntegers<short>();
            public static readonly System.UInt16[] OfUInt16 = GetIntegers<ushort>();
            public static readonly System.Int32[] OfInt32 = GetIntegers<int>();
            public static readonly System.UInt32[] OfUInt32 = GetIntegers<uint>();
            public static readonly System.Int64[] OfInt64 = GetIntegers<long>();
            public static readonly System.UInt64[] OfUInt64 = GetIntegers<ulong>();
            public static readonly System.IntPtr[] OfIntPtr = GetIntegers<nint>();
            public static readonly System.UIntPtr[] OfUIntPtr = GetIntegers<nuint>();

            public static T Next<T>(T[] values)
                => values[Source.Next(values.Length)];

            public static double Normalize(double value)
                => value == 0 ? 0.0 : value;

            public static float Normalize(float value)
                => value == 0 ? 0.0f : value;

            public static T Normalize<T>(T value)
                => value;

            // Whether two results are the same value for Dafny, which has neither negative zero nor several NaN.
            public static bool IsSame(object? first, object? second)
                => (first, second) switch
                {
                    (double X, double Y) => X.Equals(Y) || X == Y,
                    (float X, float Y) => X.Equals(Y) || X == Y,
                    (System.Runtime.CompilerServices.ITuple X, System.Runtime.CompilerServices.ITuple Y) => IsSame(X[0], Y[0]) && IsSame(X[1], Y[1]),
                    _ => Equals(first, second),
                };

            private static long NextInteger()
                => Source.NextInt64(long.MinValue, long.MaxValue);

            private static T[] Enumerate<T>(System.Func<int, T> create)
                => [.. System.Linq.Enumerable.Range(0, 500).Select(create)];

            private static T[] GetIntegers<T>()
                where T : struct, System.Numerics.IBinaryInteger<T>, System.Numerics.IMinMaxValue<T>
                =>
                [
                    T.MinValue, T.MaxValue, T.MinValue + T.One, T.MaxValue - T.One, T.Zero, T.One, .. new int[] { 2, 3, 6, 7, 10, 15, 16, 100 }.Select(T.CreateTruncating),
                    .. new int[] { -1, -2, -3, -7, -10, -100 }.Select(T.CreateTruncating), .. Enumerate(i => T.CreateTruncating(NextInteger())), .. Enumerate(i => T.CreateTruncating(Source.Next(100))),
                ];
        }
        """;

    // The methods, in a fixed order.
    public static ImmutableArray<MethodInfo> Methods { get; } =
    [
        .. new Type[] { typeof(Math), typeof(MathF) }.SelectMany(p => p.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)).OrderBy(GetSignature, StringComparer.Ordinal),
    ];

    // The documentation comment ID of a method, without its prefix.
    public static string GetSignature(MethodInfo method)
        => $"{method.DeclaringType}.{method.Name}({string.Join(',', method.GetParameters().Select(p => $"{p.ParameterType}".Replace('&', '@')))})";

    public static bool TryGetContract(MethodInfo method, out MethodContract contract)
        => ContractCatalog.TryGetMethodContract("System.Runtime", new Version(10, 0, 0, 0), GetSignature(method), out contract);

    // The program: MathCheck.Run returns a line for each method that has a wrong contract. The functions are the signatures of the framework functions.
    public static string Create(IReadOnlySet<string> functions)
    {
        StringBuilder Text = new();

        _ = Text.AppendLine("#nullable enable");
        _ = Text.AppendLine("using System.Linq;");
        _ = Text.AppendLine(Support);
        _ = Text.AppendLine("public static class MathCheck");
        _ = Text.AppendLine("{");

        for (int i = 0; i < Methods.Length; i++)
            AppendMethod(Text, Methods[i], i, functions.Contains(GetSignature(Methods[i])));

        string Calls = string.Join(", ", Enumerable.Range(0, Methods.Length).Select(i => $"Run{i}()"));

        _ = Text.AppendLine(CultureInfo.InvariantCulture, $"public static string[] Run() => [.. new string?[] {{ {Calls} }}.OfType<string>()];");
        _ = Text.AppendLine("}");

        return Text.ToString();
    }

    private static void AppendMethod(StringBuilder text, MethodInfo method, int index, bool isFunction)
    {
        MemberContract Contract = TryGetContract(method, out MethodContract Found) ? Found.Contract : MemberContract.Empty;
        List<ParameterInfo> ParameterList = [.. method.GetParameters().Where(p => !p.IsOut)];
        string Signature = GetSignature(method);
        string Names = string.Join(", ", ParameterList.Select(p => p.Name));
        string Declarations = string.Join(", ", ParameterList.Select(p => $"{p.ParameterType} {p.Name}"));

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"private static string? Check{index}({Declarations})");
        _ = text.AppendLine("{");

        foreach (Precondition Item in Contract.Preconditions)
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"if (!({Item.Condition})) return null;");

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"{GetResultType(method)} result;");
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"try {{ result = {GetCall(method, "{0}")}; }} catch (System.Exception args) {{ return \"it throws \" + args.GetType().Name; }}");

        foreach (Postcondition Item in Contract.Postconditions)
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"if (!({Item.Condition})) return {ToLiteral($"it doesn't guarantee {Item.Condition}")};");

        if (isFunction)
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"if (!Values.IsSame(result, {GetCall(method, "Values.Normalize({0})")})) return \"it is a function, and depends on the sign of zero\";");

        _ = text.AppendLine("return null;");
        _ = text.AppendLine("}");

        string Report = $"if (Check{index}({Names}) is string Reason) return {ToLiteral(Signature)} + \" with \" + ({string.Join(" + \", \" + ", ParameterList.Select(p => $"System.FormattableString.Invariant($\"{{{p.Name}}}\")"))}) + \": \" + Reason;";
        string Tables = string.Concat(ParameterList.Select(p => $"foreach ({p.ParameterType} {p.Name} in Values.Of{p.ParameterType.Name}{(ParameterList.Count > 1 ? $".Take({TableSize})" : string.Empty)}) "));
        string Randoms = string.Concat(ParameterList.Select(p => $"{p.ParameterType} {p.Name} = Values.Next(Values.Of{p.ParameterType.Name}); "));

        _ = text.AppendLine(CultureInfo.InvariantCulture, $"private static string? Run{index}()");
        _ = text.AppendLine("{");
        _ = text.AppendLine(CultureInfo.InvariantCulture, $"{Tables}{Report}");

        if (ParameterList.Count > 1)
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"for (int I = 0; I < {RandomCallCount}; I++) {{ {Randoms}{Report} }}");

        _ = text.AppendLine("return null;");
        _ = text.AppendLine("}");
    }

    private static string GetCall(MethodInfo method, string argumentFormat)
        => $"{method.DeclaringType}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => p.IsOut ? "out _" : argumentFormat.Replace("{0}", p.Name, StringComparison.Ordinal)))})";

    // The type of the result, with the names of the elements of a tuple, which the conditions use.
    private static string GetResultType(MethodInfo method)
        => method.ReturnParameter.GetCustomAttribute<TupleElementNamesAttribute>() is TupleElementNamesAttribute Attribute
            ? $"({string.Join(", ", method.ReturnType.GetGenericArguments().Zip(Attribute.TransformNames, (type, name) => $"{type} {name}"))})"
            : $"{method.ReturnType}";

    private static string ToLiteral(string text)
        => $"\"{text.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
