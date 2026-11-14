namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class TypeTranslationTest
{
    private const string Source = """
        #nullable enable
        namespace My
        {
            public class Outer<T> { public class Inner<U> { } }
            public enum Color { Red }
            public readonly struct Point { }
            public struct Mutable { }
            public interface IShape { }
            public class Holder<T> where T : class
            {
                public T? Field;
            }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);

    [TestCase(SpecialType.System_Boolean, "bool")]
    [TestCase(SpecialType.System_SByte, "int8")]
    [TestCase(SpecialType.System_Byte, "uint8")]
    [TestCase(SpecialType.System_Int16, "int16")]
    [TestCase(SpecialType.System_UInt16, "uint16")]
    [TestCase(SpecialType.System_Int32, "int32")]
    [TestCase(SpecialType.System_UInt32, "uint32")]
    [TestCase(SpecialType.System_Int64, "int64")]
    [TestCase(SpecialType.System_UInt64, "uint64")]
    [TestCase(SpecialType.System_Char, "char16")]
    [TestCase(SpecialType.System_IntPtr, "int64")]
    [TestCase(SpecialType.System_UIntPtr, "uint64")]
    public void TestSpecialTypes(SpecialType specialType, string expected)
        => Assert.That(Translate(Compilation.GetSpecialType(specialType)), Is.EqualTo(expected));

    [TestCase(SpecialType.System_IntPtr, "int32")]
    [TestCase(SpecialType.System_UIntPtr, "uint32")]
    public void TestNativeIntegers32(SpecialType specialType, string expected)
        => Assert.That(Translate(Compilation.GetSpecialType(specialType), NativeIntegerSize.Bits32), Is.EqualTo(expected));

    [Test]
    public void TestString()
    {
        string StringTrait = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        ITypeSymbol String = Compilation.GetSpecialType(SpecialType.System_String);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(String.WithNullableAnnotation(NullableAnnotation.NotAnnotated)), Is.EqualTo(StringTrait));
        Assert.That(Translate(String.WithNullableAnnotation(NullableAnnotation.Annotated)), Is.EqualTo($"{StringTrait}?"));
        Assert.That(Translate(String.WithNullableAnnotation(NullableAnnotation.None)), Is.EqualTo($"{StringTrait}?"), "A type in a nullable-disabled context can be null.");
    }

    [Test]
    public void TestArrays()
    {
        IArrayTypeSymbol Array = Compilation.CreateArrayTypeSymbol(Int32);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(Array.WithNullableAnnotation(NullableAnnotation.NotAnnotated)), Is.EqualTo("array<int32>"));
        Assert.That(Translate(Array.WithNullableAnnotation(NullableAnnotation.Annotated)), Is.EqualTo("array?<int32>"));
    }

    [Test]
    public void TestTupleAndNullable()
    {
        INamedTypeSymbol Tuple = Compilation.CreateTupleTypeSymbol([Int32, Compilation.GetSpecialType(SpecialType.System_Boolean)]);
        INamedTypeSymbol NullableInt = Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(Int32);
        INamedTypeSymbol NullableTuple = Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(Tuple);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(Tuple), Is.EqualTo("(int32, bool)"));
        Assert.That(Translate(NullableInt), Is.EqualTo("Nullable<int32>"));
        Assert.That(Translate(NullableTuple), Is.EqualTo("Nullable<(int32, bool)>"));
    }

    [Test]
    public void TestFunctionTypes()
    {
        INamedTypeSymbol Func1 = GetType("System.Func`1").Construct(Int32);
        INamedTypeSymbol Func2 = GetType("System.Func`2").Construct(Int32, Int32);
        INamedTypeSymbol Func3 = GetType("System.Func`3").Construct(Int32, Int32, Bool);
        INamedTypeSymbol Curried = GetType("System.Func`2").Construct(Int32, Func2.WithNullableAnnotation(NullableAnnotation.NotAnnotated));
        INamedTypeSymbol Higher = GetType("System.Func`2").Construct(Func2.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Bool);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(NotNull(Func1)), Is.EqualTo("() -> int32"));
        Assert.That(Translate(NotNull(Func2)), Is.EqualTo("int32 -> int32"));
        Assert.That(Translate(NotNull(Func3)), Is.EqualTo("(int32, int32) -> bool"));
        Assert.That(Translate(NotNull(Curried)), Is.EqualTo("int32 -> (int32 -> int32)"));
        Assert.That(Translate(NotNull(Higher)), Is.EqualTo("(int32 -> int32) -> bool"));
    }

    [Test]
    public void TestDeclaredTypes()
    {
        INamedTypeSymbol Outer = GetType("My.Outer`1");
        INamedTypeSymbol Inner = Outer.Construct(Int32).GetTypeMembers("Inner").Single().Construct(Bool);
        string InnerTrait = Names.Get(IdentifierKind.Trait, "T:My.Outer`1.Inner`1");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(GetType("My.Color")), Is.EqualTo(Names.Get(IdentifierKind.Enum, "T:My.Color")));
        Assert.That(Translate(GetType("My.Point")), Is.EqualTo(Names.Get(IdentifierKind.Datatype, "T:My.Point")));
        Assert.That(Translate(NotNull(GetType("My.IShape"))), Is.EqualTo(Names.Get(IdentifierKind.Interface, "T:My.IShape")));
        Assert.That(Translate(GetType("My.IShape").WithNullableAnnotation(NullableAnnotation.Annotated)), Is.EqualTo($"{Names.Get(IdentifierKind.Interface, "T:My.IShape")}?"));
        Assert.That(Translate(NotNull(Inner)), Is.EqualTo($"{InnerTrait}<int32, bool>"), "The type arguments of the containing types come first.");
    }

    [Test]
    public void TestTypeParameter()
    {
        INamedTypeSymbol Holder = GetType("My.Holder`1");
        ITypeSymbol FieldType = Holder.GetMembers("Field").OfType<IFieldSymbol>().Single().Type;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translate(Holder.TypeParameters[0]), Is.EqualTo(Names.Get(IdentifierKind.TypeParameter, "T:My.Holder`1/T")));
        AssertUnsupported(FieldType, UnsupportedCode.NullableTypeParameter, "The nullable type parameter T? is not supported.");
    }

    [Test]
    public void TestUnsupportedTypes()
    {
        INamedTypeSymbol EightTuple = Compilation.CreateTupleTypeSymbol([Int32, Int32, Int32, Int32, Int32, Int32, Int32, Int32]);
        INamedTypeSymbol NullableMutable = Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(GetType("My.Mutable"));
        INamedTypeSymbol Predicate = GetType("System.Predicate`1").Construct(Int32);
        INamedTypeSymbol NullableFunc = GetType("System.Func`1").Construct(Int32).WithNullableAnnotation(NullableAnnotation.Annotated) as INamedTypeSymbol ?? throw new AssertionException("Not a named type.");

        using IDisposable Scope = Assert.EnterMultipleScope();
        AssertUnsupported(Compilation.GetSpecialType(SpecialType.System_Single), UnsupportedCode.FloatingPoint, "The floating point type float is not supported.");
        AssertUnsupported(Compilation.GetSpecialType(SpecialType.System_Double), UnsupportedCode.FloatingPoint, "The floating point type double is not supported.");
        AssertUnsupported(Compilation.GetSpecialType(SpecialType.System_Decimal), UnsupportedCode.DecimalType, "The type decimal is not supported.");
        AssertUnsupported(Compilation.GetSpecialType(SpecialType.System_Object), UnsupportedCode.UnsupportedType, "The type object is not supported.");
        AssertUnsupported(Compilation.DynamicType, UnsupportedCode.UnsupportedType, "The type dynamic is not supported.");
        AssertUnsupported(Compilation.CreateErrorTypeSymbol(null, "Missing", 0), UnsupportedCode.UnsupportedType, "The type Missing is not supported.");
        AssertUnsupported(Compilation.CreatePointerTypeSymbol(Int32), UnsupportedCode.PointerType, "The pointer type int* is not supported.");
        AssertUnsupported(Compilation.CreateFunctionPointerTypeSymbol(Int32, RefKind.None, [], []), UnsupportedCode.PointerType, "The pointer type delegate*<int> is not supported.");
        AssertUnsupported(Compilation.CreateArrayTypeSymbol(Int32, rank: 2), UnsupportedCode.MultidimensionalArray, "The multidimensional array type int[*,*] is not supported.");
        AssertUnsupported(EightTuple, UnsupportedCode.TupleArity, "The tuple type (int, int, int, int, int, int, int, int) doesn't have between 2 and 7 elements.");
        AssertUnsupported(NullableMutable, UnsupportedCode.UnsupportedType, "The nullable value type My.Mutable? is not supported.");
        AssertUnsupported(GetType("My.Mutable"), UnsupportedCode.MutableStructure, "The structure My.Mutable is not readonly.");
        AssertUnsupported(Predicate, UnsupportedCode.UnsupportedDelegateType, "The delegate type System.Predicate<int> is not supported: only Func types, and the delegate types declared in the framework or in the compilation are.");
        AssertUnsupported(NullableFunc, UnsupportedCode.NullableFunction, "The function type System.Func<int>? can be null.");
    }

    private ITypeSymbol Int32 => Compilation.GetSpecialType(SpecialType.System_Int32);

    private ITypeSymbol Bool => Compilation.GetSpecialType(SpecialType.System_Boolean);

    private static ITypeSymbol NotNull(ITypeSymbol type)
        => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    private string Translate(ITypeSymbol type, NativeIntegerSize nativeIntegerSize = NativeIntegerSize.Bits64)
    {
        using TranslationSession Session = new(new TranslatorOptions { NativeIntegerSize = nativeIntegerSize }, TestFramework.CreateDescription(), [Compilation]);
        DafnyWriter Writer = new();

        Session.WriteType(Writer, type, Counterpart.Approximate, Location.None);

        return Writer.ToFile("Test.dfy").Content;
    }

    private void AssertUnsupported(ITypeSymbol type, UnsupportedCode code, string detail)
    {
        string Identifier = Unsupported.GetIdentifier(code);

        Assert.That(() => Translate(type), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo($"{Identifier}: {detail}"));
    }

    private INamedTypeSymbol GetType(string metadataName)
        => Compilation.GetTypeByMetadataName(metadataName) ?? throw new AssertionException($"The type {metadataName} is not found.");
}
