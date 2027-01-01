# Contract Analysis With Dafny - Framework - Specifications

This is the specification document for the framework library that is part of the Contract Analysis With Dafny (CAWD) toolchain.

## Summary

This section is informative only. It provides some context.

The Dafny language supports features related to code verification that C# lacks: preconditions and postconditions, static analysis of the execution flow, detection of infinite recursions, and so on. Rather than trying to add support for them using a dedicated system, the CAWD toolchain converts C# source to its Dafny equivalent, then verifies the code, and finally converts Dafny errors back to C#.

Most C# code uses the .NET runtime one way or another, for instance with collections like `List<T>`. Since `List<T>` is not in the code to be translated, a naive verification with Dafny would report undefined symbols.

To solve this problem, the CAWD framework provides a pre-compiled Dafny library that declares these symbols. By combining the translated code and the framework library, Dafny can verify the program. The contract catalog of C#V tells which .NET methods the framework declares. In this version, the declarations of .NET methods have no preconditions and no postconditions (see the [Future Features](#future-features) section).

This is a proof of concept. Not every method of the runtime or of third-party libraries is available at first, only a subset.

## Architecture

The framework is built by a .NET tool, the framework builder, targeting .NET 10. It is run every time the framework must be regenerated, typically after a change in the CAWD translation library, in the contract catalog, or in the resources of the builder.

The builder produces two files, written in the resource directory of the translation library project, which embeds them:
+ `CawdFramework.doo`, the Dafny library of the framework.
+ `CawdFramework.json`, the framework manifest (see the [Framework Manifest](#framework-manifest) section).

It also writes a third file next to them, `CawdFramework-Audit.md`, which the translation library doesn't embed: the report of the .NET types that the framework would declare better than the contract catalog (see the [Audit Report](#audit-report) section).

Any client of the translation library therefore has the framework available (see the [Embedding in the Translation Library](#embedding-in-the-translation-library) section). The client obtains `CawdFramework.doo` with the `OpenFrameworkLibrary` method of the translation library, writes it to a file, and gives it to Dafny with the `--library` option, as specified in the CAWD Framework section of the [CAWD Translation Library specification](CAWD-TranslationLibrary-Specifications.md). The translation library reads `CawdFramework.json` itself.

For this proof of concept, the framework is a single Dafny library. This avoids dependencies between libraries, which Dafny requires to be built in order, each with the libraries it depends on.

All classes of the builder are grouped in the `CSharpV.Cawd.Framework` namespace.

The builder is the `CawdFramework` project of the CawdTranslation solution, in the `CawdFramework` directory, next to the `CawdTranslation` project of the translation library, with the assembly name `CSharpV.Cawd.Framework`. It is not packaged: it is only run from the solution. Its resources, the manifest source and the Dafny models, are in that project, and its tests are in the `Test/CawdFramework.Test` project. The translation library makes its internal services visible to the builder with `[InternalsVisibleTo("CSharpV.Cawd.Framework")]`, and to the tests of the builder.

### Versioning

This is version 1.0 of the specification.

Future versions of the specification must update the version number as follows:
+ If features are added, only the minor version number is incremented.
+ If existing features are modified or removed, the major version number is incremented, and the minor version number is reset to zero.

The framework is embedded in the CAWD translation library, so it is released with it, at the same version, and is built with that version of the translation library. It is also built with one version of the contract catalog package, recorded in the manifest. The translation library must use the same version of the contract catalog: otherwise, the catalog could have contracts for methods that the framework doesn't declare, or the reverse.

## Overall Specifications

The following considerations apply:
+ Unless specified otherwise, matching two strings is done using ordinal string comparison.
+ The builder reports errors and warnings on the standard error stream, as specified in the [Messages](#messages) section.

All names for parameters or members are provided in PascalCase format for simplicity. This doesn't preclude the actual name casing in the implementation. For example, camelCase is a usual choice for parameters. This specification doesn't attempt to enforce casing.

## Resources

The builder has the following inputs.

### Contract Catalog

The builder references the contract catalog package (`CSharpV.Contracts.Catalog`), and queries it with `TryGetAssemblyVersionList`, `TryGetMethodContract` and `TryGetPropertyContract`. The version of the package is recorded in the manifest.

### Reference Assemblies

The builder loads the reference assemblies of .NET 10 into a Roslyn compilation that has no source, so that the symbols of the declared types and methods can be obtained from their documentation comment IDs. Their signatures are those that the code to translate refers to.

The reference assemblies come from the `Microsoft.NETCore.App.Ref` package, at a version fixed in the builder project, rather than from the SDK installed on the machine, so that two builds give the same result. The builder project downloads the package with a `PackageDownload` item, and the builder reads the assemblies from the `ref/net10.0` directory of the package, in the global packages folder of NuGet: the directory given by the `NUGET_PACKAGES` environment variable if it is set, and `.nuget/packages` in the profile directory of the user otherwise. The version of the package is recorded in the manifest, as `ReferencePackVersion`.

### External Assemblies

The framework can also declare types of assemblies that are not in the reference pack, the external assemblies, when these types behave as values that Dafny can model exactly. The builder loads them into the compilation of the reference assemblies, so that the symbols of their types and members can be obtained from their documentation comment IDs too.

In this version, the only external assembly is `MpfrDotNet`, the assembly of the `dlebansais.MpfrDotNet` package, which declares the exact rational and integer types `MpirDotNet.mpq_t` and `MpirDotNet.mpz_t` (see the [Exact Rationals](#exact-rationals) section). As for the reference pack, the package has a fixed version, 1.1.1, set in `PackageVersions.props` at the root of the repository, which the builder project imports, and the builder project downloads it with a `PackageDownload` item. The builder reads `MpfrDotNet.dll` from the `lib/netstandard2.0` directory of the package, in the global packages folder of NuGet, found as for the reference pack: the `netstandard2.0` assembly has the members that a project of any target framework that references the package can use.

The manifest source lists each external assembly, by name, with the versions of the assembly that the declarations of its types are valid for, a strict list: for `MpfrDotNet`, `1.1.1.18`, the version of the assembly of MpfrDotNet 1.1.1. The builder checks that each declared type is in a reference assembly, or in an external assembly of the list whose loaded version is listed (see the [Operations](#operations) section). The list is written in the framework manifest, as `ExternalAssemblies`, for the translation library, which recognizes the types of these assemblies by their documentation comment IDs.

An external assembly is not a reference assembly: it is not listed in `RuntimeAssemblies`, its exception classes are not declared (see the [Exception Classes](#exception-classes) section), and its types are not audited (see the [Audit Report](#audit-report) section).

The following is informative. The versions are listed because a declaration is only valid for the behavior of the version it was written for: MpfrDotNet 1.1.0 is not listed, since its constructors don't canonicalize the values by default, which makes its comparisons wrong, and its finalizers leak.

### Manifest Source

The manifest source is an embedded resource, `ManifestSource.json`, written by hand. It has the format of the framework manifest (see the [Framework Manifest](#framework-manifest) section), without the members that the builder computes: `CatalogVersion`, `ReferencePackVersion`, `RuntimeAssemblies`, `Assemblies`, `MemberClauses` and `ExcludedMethods`, and the `Assembly` of each type and the `HasBody` of each function. It lists the external assemblies (see the [External Assemblies](#external-assemblies) section), the declared types, with the base class and the interfaces that the framework declares for them, the collections and those whose `Elements` function reads no mutable state, the derivable classes (see the [Derivable Classes](#derivable-classes) section), and the framework functions.

The manifest source also has a member that the framework manifest doesn't have, `AcceptedTypes`: an array of objects, each with an `Id`, the documentation comment ID of a .NET type that the framework doesn't declare, and a `Reason`, a short text that tells why the type is left to the contract catalog, such as `domain-specific collection`. They are the types that a review of the audit report accepted as left to the catalog: the report doesn't flag them (see the [Audit Report](#audit-report) section). They are not written in the framework manifest, since the translation library doesn't use them.

The members of a declared type are not listed: they are obtained from the reference assemblies, or from the external assembly that contains the type. Its public methods, constructors and property accessors are declared, whether the contract catalog has a contract for them or not, unless their declaration cannot be generated (see the [Operations](#operations) section). The catalog only has an entry for the methods whose documentation states a condition or an exception, and its contracts only decide whether a method can throw.

### Dafny Models

The Dafny models are embedded resources, `.dfy` files written by hand, grouped in subdirectories named after the assembly that contains the .NET types they model, such as `System.Runtime` or `System.Collections`, or `MpfrDotNet` for an external assembly. The names of the subdirectories make it easier to locate a type based on the .NET documentation, and have no other effect.

The Dafny models contain what cannot be generated from the contract catalog, because the translation library cannot produce it:
+ The declarations with a fixed name required by the translation library: the integer types (`int8` to `uint64`), `char16`, `StringLiteral`, `ArrayLength`, `ArrayElements`, `Outcome`, `Nullable`, the `typeof` functions `TypeOf<T>()` and `TypeOfId(id: string)`, which return the trait of `System.Type`, whose declaration is generated, and `TypeIdOf`, the inverse of `TypeOfId`, the LINQ functions `LinqWhere`, `LinqSelect`, `LinqReverse`, `LinqClamp`, `LinqSumInt32`, `LinqSumInt64`, `LinqMaxByInt32`, `LinqMaxByInt64`, `LinqAggregate` and `LinqReduce`, the bitwise functions `BitAnd_<<t>>`, `BitOr_<<t>>`, `BitXor_<<t>>` and `BitNot_<<t>>` for each integer type *t*, the shift functions `ShiftLeft_<<t>>`, `ShiftRight_<<t>>` and `UnsignedShiftRight_<<t>>` for `int32`, `uint32`, `int64` and `uint64`, the truncation functions `Wrap_<<t>>` for each integer type and for `char16`, `IntegerText`, `FrozenDictionaryOf`, `FrozenSetOf`, `Interleave` and `Cell<T>`, the declarations of the floating-point model (see the [Floating Point](#floating-point) section), `decimal128` and the declarations of its model (see the [Decimal](#decimal) section), and the newtypes `rational` and `integer` of the exact rational and integer types of MpfrDotNet (see the [Exact Rationals](#exact-rationals) section).
+ The members of the integer types and of `char16` that the translated code calls, such as `ToString(System.IFormatProvider)` of `System.Int32` or the static `IsAsciiDigit(System.Char)` of `System.Char`, declared in the newtype with the name given by the translation library (see the [Names](#names) section), and likewise the members of `MpirDotNet.mpq_t` and `MpirDotNet.mpz_t`, in `rational` and `integer`.
+ The types that have a Dafny model, rather than generated declarations, and their members. An enum of .NET, such as `System.StringComparison`, is always modeled, since the builder only generates the declarations of classes and interfaces. For example, `System.String` is a trait with a `const Value: seq<char16>` field, and its framework functions, such as `Substring`, have bodies or postconditions written in terms of `Value`. A collection, such as `List<T>`, declares the `Elements` function.

A Dafny model uses the names that the translation library gives to the type and to its members (see the [Names](#names) section). Several modeled types can share a declaration: `System.Single` and `System.Double` both declare their members in `FloatValue`. A name declared in a shared declaration must then be the name of a member of one of the types that share it. A type whose trait is declared in a Dafny model is marked as such in the manifest source, and the builder doesn't generate its declaration. The model declares all the members of the type that the framework declares: Dafny has no partial types, so the builder cannot add generated members to a trait, a class or a datatype written in a model. The model of a static class can instead ask the builder to write them in its text: the comment `// <members of <<type>>>`, where *type* is the full C# name of the class, such as `// <members of System.Math>`, is replaced with the declarations of the members that the model doesn't declare, generated as those of a type that is not modeled. A member listed in the framework functions is generated as `static function {:axiom}`, with the clauses of its contract. Without this comment, the other public methods, constructors and accessors of a modeled type are not declared, and the builder lists them in `ExcludedMethods`, so that the translation library reports their uses as not supported. For example, the model of `System.HashCode` declares only `Combine<T1, T2>`, and its other overloads of `Combine`, `Add` and `ToHashCode` are excluded.

A method of a model whose contract in the catalog states no exception, or that has no entry in the catalog, such as `Combine<T1, T2>`, cannot throw, and its declaration in the model returns its result directly rather than an `Outcome`, as the translation library requires (see the Throwing Methods section of its specification).

#### Floating Point

`System.Single` and `System.Double` are modeled types, whose values are those of the datatype `FloatValue = Finite(v: real) | PosInf | NegInf | NaN`, restricted by the subset types `float32` and `float64` to the finite values that the type can represent. Negative zero is not represented. The predicates `IsRepresentable32` and `IsRepresentable64` are opaque, and the rounding functions `Round32` and `Round64` have no body: Dafny knows only the following properties, which are true of IEEE 754 rounding to nearest, ties to even, so that what it proves holds for the C# code. They are stated as the postconditions of the rounding functions and as lemmas with the `{:axiom}` attribute, the only trusted declarations of the model. *T* is the overflow threshold, 2<sup>1024</sup> − 2<sup>970</sup> for `double` and 2<sup>128</sup> − 2<sup>103</sup> for `float`.
+ R1: a value at or above *T* in absolute value rounds to an infinity, and a value below *T* to a finite value.
+ R2: a representable value is unchanged.
+ R4: the rounding is symmetric (lemma `RoundIsSymmetric64`).
+ R5: the rounding preserves order (lemma `RoundIsMonotonic64`, without trigger, called by the arithmetic operators).
+ R6: the error is at most \|*x*\| · 2<sup>−53</sup> + 2<sup>−1075</sup> for `double`, and \|*x*\| · 2<sup>−24</sup> + 2<sup>−150</sup> for `float`.
+ R7: the integral parts of a representable value are representable (lemma `IntegralPartsAreRepresentable64`).
+ R8: the negation of a representable value is representable (lemma `NegationIsRepresentable64`).
+ R9: a value representable as a `float` is representable as a `double` (lemma `SingleIsDouble`).
+ R10: *m* · 2<sup>*k*</sup> is representable if \|*m*\| < 2<sup>53</sup> and −1074 ≤ *k* ≤ 971 for `double`, and if \|*m*\| < 2<sup>24</sup> and −149 ≤ *k* ≤ 104 for `float` (lemma `BinaryValueIsRepresentable64`).

The lemmas have the same names with the suffix `32` for `float`. R3, that the integers up to 2<sup>53</sup>, or 2<sup>24</sup>, in absolute value are representable, is a lemma proven from R10.

The model declares, with fixed names, for `double` and with the suffix `32` for `float`:
+ `Literal64(v, m, k)`, the literal of exact value *v* = *m* · 2<sup>*k*</sup>, whose precondition, checked by Dafny on the literals written by the translation library, states R10's conditions and the value. 2<sup>*k*</sup> is computed from two tables of literals, so that Dafny evaluates it without recursion.
+ The operators `Add64`, `Subtract64`, `Multiply64` and `Divide64`, whose precondition excludes a division by zero, `Negate64` and `Abs64`. The postcondition of a rounding operator states, for each finite operand, that the result is on the same side of it as the exact result, from R5 and R2. Three other postconditions, from the same properties, give the sign of a result, so that it can be the argument of `Sqrt`: `x * x` is not negative if *x* is not NaN, `x - y` is not negative if *x* and *y* are finite and *x* ≥ *y*, and not positive if *x* ≤ *y*, and `x / y` is not negative if *x* is not negative and *y* is finite and positive.
+ The conversions `IntegerToFloat64`, exact up to 2<sup>53</sup>, `Float32ToFloat64`, exact, `Float64ToFloat32`, rounded, and `FloatTruncate`, the value of a finite value truncated toward zero, for the conversions to integer types.
+ The functions `Saturate64_<<t>>` and `Saturate32_<<t>>` for each integer type *t* and `char16`, the saturating conversion of .NET 9 and later: 0 for NaN, and the bounds of *t* for the infinities and the values out of its range. For the types of 8 and 16 bits and `char16`, .NET saturates to the range of `int32`, then keeps the low bits: 128.0 gives −128 as `int8`, and `PosInf` gives −1.
+ `Floor64`, `Ceiling64`, `Truncate64` and `RoundToEven64`.
+ The comparisons `FloatLess`, `FloatLessOrEqual`, `FloatGreater`, `FloatGreaterOrEqual`, `FloatEqual` and `FloatNotEqual`, for both types, which are false if an operand is NaN, except `FloatNotEqual`. Dafny's `==` on `FloatValue` is the equality of `Equals`, for which NaN is equal to itself.

`System.Math` and `System.MathF` are modeled static classes whose model asks for the other members (see the [Math](#math) section). The models declare, as framework functions that read no mutable state, `IsNaN`, `IsFinite`, `IsInfinity`, `IsPositiveInfinity`, `IsNegativeInfinity`, `IsNormal`, `IsSubnormal`, `Equals` and `CompareTo` of `System.Single` and `System.Double`, and `Abs`, `Min`, `Max`, `Sign`, `Floor`, `Ceiling`, `Truncate` and `Round` without other argument of `System.Math` and `System.MathF` for the overloads that take `float` or `double`. The precondition of `Sign` excludes NaN, for which .NET throws `ArithmeticException`. The other members of `System.Single` and `System.Double` are excluded.

#### Math

The members of `System.Math` and `System.MathF` that their models don't declare have handwritten contracts in the contract catalog, and their declarations are generated in the models. These contracts follow these rules:
+ A precondition only prevents an exception. `Math.Sqrt(-1)` is NaN, and is not rejected.
+ The postconditions describe NaN, both when an argument is NaN and when the method produces it, and give the range of the result when it is known. The result can be infinite.
+ A postcondition is true for the C# code itself: its text, compiled and run after the call, gives `true`.

They are framework functions that read no mutable state, so two calls with the same arguments give the same result, with these exceptions, which are methods:
+ `Atan2`, `CopySign`, `Pow`, `ReciprocalEstimate` and `ReciprocalSqrtEstimate`, whose result depends on the sign of zero, which the model doesn't represent. `Math.Atan2(0.0, -1)` is π and `Math.Atan2(-0.0, -1)` is −π: as a function of the model, `Atan2` would have two results for the same arguments.
+ The overloads of `DivRem` and `BigMul` that have an `out` parameter.

*T* is `double` or `float`, and π is `Math.PI` or `MathF.PI`. The first parameter is called *x* here, whatever its .NET name. "Sign of *x*" means: `result >= 0` if `x >= 0`, and `result <= 0` if `x <= 0`.

##### One Floating-Point Argument

Unless stated, the result is NaN if *x* is NaN.

| Method | Result | Finite if |
|--------|--------|-----------|
| `Sqrt` | ≥ 0 if *x* ≥ 0, otherwise NaN. From *x* to 1 if *x* is from 0 to 1, and from 1 to *x* if *x* ≥ 1 | *x* is finite and ≥ 0 |
| `Cbrt`, `Asinh` | Sign of *x* | *x* is finite |
| `Sin`, `Cos`, and both results of `SinCos` | From −1 to 1 if *x* is finite, otherwise NaN | *x* is finite |
| `Tan` | NaN if *x* is infinite | *x* is finite |
| `Asin` | From −π/2 to π/2 if *x* is from −1 to 1, otherwise NaN | Not NaN |
| `Acos` | From 0 to π if *x* is from −1 to 1, otherwise NaN | Not NaN |
| `Atan` | From −π/2 to π/2 | Not NaN |
| `Sinh` | Sign of *x* | Not stated |
| `Cosh` | ≥ 1 | Not stated |
| `Tanh` | From −1 to 1, sign of *x* | Not NaN |
| `Acosh` | ≥ 0 if *x* ≥ 1, otherwise NaN | *x* is finite and ≥ 1 |
| `Atanh` | Sign of *x* if *x* is from −1 to 1, otherwise NaN | −1 < *x* < 1 |
| `Exp` | ≥ 0. ≥ 1 if *x* ≥ 0, and ≤ 1 if *x* ≤ 0 | Not stated |
| `Log`, `Log2`, `Log10` | ≥ 0 if *x* ≥ 1, ≤ 0 if *x* is from 0 to 1, NaN if *x* < 0 | *x* is finite and > 0 |
| `BitIncrement` | > *x*, or *x* if *x* is +∞ | Not stated |
| `BitDecrement` | < *x*, or *x* if *x* is −∞ | Not stated |
| `ILogB` | `int.MinValue` if *x* is 0, `int.MaxValue` if *x* is NaN or infinite, otherwise from −1074 to 1023, or −149 to 127 for `float` | |
| `ReciprocalEstimate` | Sign of *x*, if *x* is not 0 | Not stated |
| `ReciprocalSqrtEstimate` | ≥ 0 if *x* > 0, NaN if *x* < 0, except for a subnormal `float`, whose result depends on the processor | Not stated |

##### Several Arguments

| Method | Precondition | Result |
|--------|--------------|--------|
| `Atan2(y, x)` | | NaN if an argument is NaN, otherwise from −π to π, with the sign of *y* if *y* is not 0 |
| `Pow(x, y)` | | ≥ 0 if *x* > 0 and *y* is not NaN. 1 if *y* = 0 or *x* = 1, even if the other argument is NaN. *x* if *y* = 1. For *y* ≥ 0: ≥ 1 if *x* ≥ 1, and from 0 to 1 if *x* is from 0 to 1 |
| `CopySign(x, y)` | | The absolute value of *x*, with the sign of *y* if *y* is not 0 or NaN |
| `IEEERemainder(x, y)` | | NaN if an argument is NaN, *x* is infinite or *y* = 0. Otherwise at most \|*y*\| in absolute value |
| `MaxMagnitude`, `MinMagnitude` | | NaN if an argument is NaN, otherwise one of the arguments, with the larger or smaller absolute value |
| `FusedMultiplyAdd(x, y, z)` | | NaN if an argument is NaN. Not NaN if *x* and *y* are finite and *z* is not NaN |
| `Log(a, newBase)` | | NaN if an argument is NaN or < 0, or if *newBase* = 1. If *a* > 0 and *newBase* > 1 is finite: ≥ 0 if *a* ≥ 1, otherwise ≤ 0 |
| `ScaleB(x, n)` | | Sign of *x*. *x* if *n* = 0 |
| `Round`, with digits, a mode, or both | Digits from 0 to 15, or 0 to 6 for `float`. A defined mode | Sign of *x*. Finite if *x* is finite |
| `Clamp` | `!(min > max)` | NaN if *value* is NaN, otherwise one of the arguments, ≥ *min* and ≤ *max* unless they are NaN |

`Clamp` with a NaN bound doesn't throw.

.NET 11 accepts more than 15 digits in `Round`. The precondition remains that of .NET 10, which is the version of the framework.

##### Integers and Decimal

| Method | Precondition | Result |
|--------|--------------|--------|
| `Abs` | Not the minimum value | ≥ 0, and *value* or −*value* |
| `Max`, `Min` | | One of the arguments, and ≥ or ≤ both |
| `Sign` | | 1, 0 or −1 |
| `Clamp`, also for `decimal` | `max >= min` | From *min* to *max*, and one of the arguments. *value* if it is in the range, for integers |
| `DivRem` | `right != 0`, and not the minimum value divided by −1 for `int`, `long` and `nint` | `Quotient * right + Remainder == left`, and the sign and range of `Remainder` |
| `BigMul(int, int)`, `BigMul(uint, uint)` | | The exact product |

These methods have only their preconditions, if any, and no postcondition:

+ `DivRem(sbyte, sbyte)` and `DivRem(short, short)`: −128 / −1 gives −128, without exception, so the equality is not always true.
+ `DivRem` with an `out` parameter: this parameter is named `result`, as the returned value in a condition.
+ `BigMul` that returns the high part of the product, or an `Int128` or `UInt128`.

The following is informative. Exact values are not known: Dafny cannot prove `Math.Sqrt(4) == 2`. The declarations are generated with the default size of `nint`, 64 bits, so the overloads that take `nint` or `nuint` are not usable with the `NativeIntegerSize` option set to `Bits32`: their types are different in Dafny, which reports an error.

#### Decimal

`System.Decimal` is a modeled type, declared as a newtype `decimal128` based on `real`, whose values satisfy `IsDecimal(x)` and are from `decimal.MinValue` to `decimal.MaxValue`, bounds that Dafny therefore knows of any value. `IsDecimal(x)` states that *x* = *m* / 10<sup>*s*</sup>, with \|*m*\| < 2<sup>96</sup> and 0 ≤ *s* ≤ 28. It is defined, as is `HasDecimals(x, s)`, which states that *x* has at most *s* decimals, but both are opaque: Dafny knows of them what the functions of the model state. Trailing zeros and negative zero are not represented.

The rounding function `RoundDecimal` has no body. Its precondition is that \|*x*\| is less than the overflow threshold *T* = 2<sup>96</sup> − 1/2. The following properties of the rounding are true of .NET. D1 to D4 are the only trusted declarations of the model:
+ D1: a value below *T* in absolute value rounds to a `decimal`. .NET throws `OverflowException` for the other values.
+ D2: a value of `decimal` is unchanged.
+ D3: the rounding preserves order (lemma `DecimalRoundIsMonotonic`, without trigger, called by the operators).
+ D4: the error is at most 5 · 10<sup>−29</sup>, or at most 5 · \|*x*\| / *T*.
+ D5: a sum or a difference of values with at most *s* decimals has at most *s* decimals. This is proven (lemma `SumHasDecimals`).
+ D6: a value with at most *s* decimals, less than 2<sup>96</sup> / 10<sup>*s*</sup> in absolute value, is a value of `decimal`. This is proven (lemma `FitsDecimal`).

The model declares, with fixed names:
+ `LiteralDecimal(v, s)`, the literal of value *v* with at most *s* decimals, whose precondition is checked by Dafny on the literals written by the translation library.
+ `SplitText`, `HasSameElements`, `CallResult` and `IsSafeCall`, the functions of the contract helpers `Split`, `HasSameElements`, `Succeeds` and `IsSafeCall` (see the Contract Helpers section of the specification of the translation library). `SplitText`, `CallResult` and `IsSafeCall` have no body: they are axioms, and nothing is stated about the value of the last two.
+ `RealProduct` and `RealQuotient`, the product and the quotient of real numbers in the precondition of a product of `decimal` and in the contract helper `Fits`.
+ `AddDecimal`, `SubtractDecimal`, `MultiplyDecimal` and `DivideDecimal`, whose precondition excludes an overflow and a division by zero, and `NegateDecimal`, which is exact. Their postconditions state that the result is on the same side of each operand as the exact result, and for a product and a quotient, its sign according to the signs of the operands, that a product is not larger than an operand, in absolute value, if the other one is at most 1, and that a quotient is not larger than the dividend if the divisor is at least 1. The condition \|*x* / *y*\| < *T* of `DivideDecimal` is written \|*x*\| < *T* · \|*y*\|, which Dafny proves more easily. Those of `AddDecimal` and `SubtractDecimal` state D5, and that the result is exact if D6 applies to it.
+ `DecimalOfInteger`, the exact conversion of an integer, and `DecimalTruncate`, the value truncated toward zero, for the conversions to integer types.
+ `RoundDecimalTo(x, s, isAwayFromZero)`, for the `Round` methods. The result is exact, and that it is a value of `decimal` is proven. Its postcondition states that the result has at most *s* decimals, and is *x* if and only if *x* has at most *s* decimals, which is how a C# condition states it.

The models declare, as framework functions that read no mutable state, `Equals(decimal)`, `CompareTo(decimal)`, `Add`, `Subtract`, `Multiply`, `Divide`, `Negate`, `Floor`, `Ceiling`, `Truncate` and `Round` of `System.Decimal`, and `Abs`, `Min`, `Max`, `Sign`, `Floor`, `Ceiling`, `Truncate` and `Round` of `System.Math` for the overloads that take `decimal`. The number of decimals of `Round` must be from 0 to 28, and its `System.MidpointRounding`, a modeled enum, must be `ToEven` or `AwayFromZero`. The other members are excluded.

#### Exact Rationals

`MpirDotNet.mpq_t` and `MpirDotNet.mpz_t`, the exact rational and integer types of the external assembly `MpfrDotNet` (see the [External Assemblies](#external-assemblies) section), are modeled types, declared in the model `MpfrDotNet/Rational.dfy`. Their members are declared in two newtypes without constraint, with fixed names, as the members of `System.Int32` are declared in `int32`: `newtype rational = real` for `mpq_t`, and `newtype integer = int` for `mpz_t`. The translation library gives these names to the two types, which it recognizes by their documentation comment IDs, so that the builder accepts the members that the model declares in these newtypes (see the [Names](#names) section). `MpirDotNet.Rounding` is a modeled enum, `newtype <<#name>> = int32`, with the name that the translation library gives to an enum.

The following is informative. An instance of these types is a reference to a native value, but the members that the model declares never modify an instance: an operator creates a new instance, and the other members read a value. Within this subset, an instance can be modeled by its value. The arithmetic of MpfrDotNet is exact, so the bodies are written with the operators of `real` and `int`, and Dafny reasons on the values that the code computes, without rounding, except in the conversions to `float` and `double`.

The model declares, as framework functions that read no mutable state:
+ Of `mpq_t`: the operators `+`, `-`, `*`, `/` and unary `-`, the comparisons and the equality with an `mpq_t`, with an `mpz_t` on the right, and with a `long`, an `ulong` or a `double` on either side, the implicit conversions from `int`, `uint`, `long`, `ulong`, `float` and `double`, the explicit conversions to `double` and `float`, the constructors without parameter and from an `mpq_t`, an `mpz_t`, a `long`, an `ulong`, a `double`, and a numerator and a denominator, `long` and `ulong`, `ulong` and `ulong`, or `mpz_t` and `mpz_t`, including the obsolete overloads of these last three with a `canonicalize` parameter, which is ignored, since every value of MpfrDotNet 1.1.1 is canonical, and the members `Sign`, `Abs`, `Inverse`, `Equals(mpq_t)`, `IsEqualTo`, `CompareTo` with an `mpq_t`, an `mpz_t`, a `long`, an `ulong` or a `double`, `GetNumerator` and `GetDenominator`.
+ Of `mpz_t`: the operators `+`, `-` and `*` with an `mpz_t`, or with a `long` or an `ulong` on either side, unary `-`, `++` and `--`, the comparisons and the equality with an `mpz_t`, and with an `int`, an `uint`, a `long`, an `ulong`, a `float` or a `double` on either side, the implicit conversions from `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double` and `System.Numerics.BigInteger`, the explicit conversions to the same types, the constructors without parameter and from an `mpz_t`, an `int`, an `uint`, a `long`, an `ulong`, a `double` or a `BigInteger`, the static properties `Zero`, `One`, `Two`, `Three`, `Ten`, `NegativeOne`, `NegativeTwo`, `NegativeThree` and `NegativeTen`, and the members `Sign`, `Abs`, `Equals(mpz_t)`, `CompareTo` with an `mpz_t`, a `long`, an `ulong`, a `float` or a `double`, and `Quotient` and `Remainder` with an `mpz_t` or an `ulong` divisor and a `Rounding`.

The constructors are static functions of the newtypes, as the constructor `#ctor(System.Char,System.Int32)` of `System.String` is a static function of its trait. The declarations follow these rules:
+ A parameter that is nullable in C#, `mpq_t?` or `mpz_t?`, has the type `Nullable<rational>` or `Nullable<integer>`, and the other parameters of these types have the type `rational` or `integer`. The comparisons and the equality follow the order of MpfrDotNet, in which `null` is before any value: `null < x` is true for an `x` that is not `null`, `null <= null` and `null == null` are true, and `null < null` is false. `Equals` is false for `null`.
+ A comparison with a `double` or a `float`, which `float32` and `float64` represent, compares with its exact value, `v` of `Finite(v)`. When the other operand is not `null`, a comparison with NaN is false, except `!=`, which is true, and an infinity compares as a value greater than any rational, for `PosInf`, or smaller, for `NegInf`. `null` is before any `double`, including NaN, as in MpfrDotNet.
+ Only the sign of the result of `CompareTo` is specified, as for `CompareTo(System.Int32)`: MPIR and GMP don't guarantee that it is -1, 0 or 1. It is positive for `null` and for NaN. `Sign` is -1, 0 or 1.
+ The exceptions that MpfrDotNet throws are preconditions: `DivideByZeroException`, for a zero divisor of `/`, a zero value of `Inverse`, and a zero denominator of a constructor, `OverflowException`, for NaN or an infinity converted to `mpq_t` or `mpz_t`, and for an `mpz_t` out of the range of the integer type it is converted to.
+ A `double` or a `float` converted to `mpq_t` gives its exact value, and to `mpz_t` its value truncated toward zero, `FloatTruncate`. An `mpq_t` converted to `double` or `float` is rounded to nearest, `Round64` or `Round32`, and an `mpz_t` is converted as an integer of C#, `IntegerToFloat64` or `IntegerToFloat32`. The conversions from and to `BigInteger` use `BigIntegerIntegerOf` and `BigIntegerOf`, of the model of `BigInteger`, and are exact.
+ `GetNumerator` and `GetDenominator` have no body: their postconditions state that the denominator is positive, that the numerator divided by the denominator, as reals, is the value, and, for an integer value, a value equal to its floor, that the denominator is 1 and the numerator is the value, and that the floor division of the numerator by the denominator, `/` on `int`, is the floor of the value. They don't state that the fraction is canonical in general, which Dafny cannot use without nonlinear reasoning, but only this consequence of it, which is sound since every value of MpfrDotNet 1.1.1 is canonical, and the canonical fraction of an integer has the denominator 1. With it, Dafny proves that the floor of an integer value, computed with `Quotient`, is that value. The floor division is stated because Dafny cannot derive it from the quotient of the reals without nonlinear reasoning, and it is true of any fraction with a positive denominator: with it, Dafny proves that the floor *f* of a value *x*, computed with `Quotient`, is such that *f* <= *x* < *f* + 1.
+ `Quotient` and `Remainder` require the rounding `Rounding.TowardNegativeInfinity`, 2, and a positive divisor, and give the Euclidean division of Dafny, `/` and `%`, which is the floor division for a positive divisor. The other rounding modes, including the default one, `Rounding.TowardZero`, are not supported.

The other public members of `mpq_t` and `mpz_t` are not declared, and are excluded, as for any modeled type: `/` and `%` of `mpz_t`, which truncate the quotient toward zero, the shifts and the bitwise operators, the members that modify an instance or depend on its identity, such as `SetNumerator`, `Canonicalize`, `Swap`, `Clone`, `CreateArray` and `ClearArray`, `ToString`, the members of `IConvertible`, the constructors from a string, from an `mpf_t`, from a `bitcount_t` and from a byte array, the number-theoretic members of `mpz_t`, such as `Divide`, `Pow` or `Sqrt`, `Equals(object)`, `CompareTo(object)`, `GetHashCode` and `Dispose`. The following is informative: the translation library can support the constructors from a constant string and `Dispose` without declarations of the framework.

#### Comparer Parameters

A parameter of type `IEqualityComparer<T>` of a constructor or of a method of a model, such as the constructor `HashSet<T>(IEqualityComparer<T>?)`, has the Dafny type `object?`, or `object` if it is not nullable, rather than the trait of the interface. .NET declares the comparers with nullable type arguments, such as `StringComparer`, which implements `IEqualityComparer<string?>`, and C# converts them to `IEqualityComparer<string>` by contravariance, while Dafny doesn't allow variance on the type parameters of traits: `StringComparer.Ordinal` couldn't be passed to the constructor of a `HashSet<string>`. No model states anything about a comparer, so the wider type loses nothing. A result of type `IEqualityComparer<T>`, such as that of the `Comparer` property, keeps the trait of the interface. A method of a derivable class is redeclared by the translation library with the types of .NET (see the [Derivable Classes](#derivable-classes) section), so the comparer parameters that can be widened are those of constructors and of the methods of types that are not derivable.

## Operations

The builder executes the following operations, in order:
1. Read the manifest source, and check it. An unknown documentation comment ID, a type listed twice, a base class or an interface that the type doesn't have in .NET, a derivable type that is not a class or whose declared base class is not derivable, a type whose `Elements` function reads no mutable state but that is not a collection, and a type with a default value that is not a modeled readonly structure, and a type that is not modeled whose declared base class or interface is modeled, are errors. For the accepted types, an unknown documentation comment ID, a type listed twice, a type that the framework declares, including the exception classes, and an empty reason, are errors. An external assembly listed twice, a declared type whose assembly is neither a reference assembly nor an external assembly of the manifest source, and a declared type of an external assembly whose loaded version is not one of the versions listed for it, are errors (see the [External Assemblies](#external-assemblies) section). A generated declaration cannot extend a modeled type, since it would have to redeclare the members of the model with their clauses.
2. For each assembly that contains a declared type, select the contract version: the highest version returned by `TryGetAssemblyVersionList` for the name of the assembly that is not greater than the version of the reference assembly. If there is none, the assembly has no contracts: the methods of its types are declared as those of any assembly, and none of them can throw.
3. Add the exception classes to the declared types (see the [Exception Classes](#exception-classes) section). For each declared type that is not modeled, generate its declaration (see the [Type Declarations](#type-declarations) section).
4. For each declared type that is not modeled, and for each public method and constructor of the type that is declared by the type itself rather than inherited, such as from `object`, generate the declaration of the method (see the [Method Declarations](#method-declarations) section), whether the contract catalog has a contract for it or not. The contract, queried with the assembly name, the contract version and the documentation comment ID of the method without its `M:` prefix, decides whether the method can throw, and gives the clauses of its declaration (see the [Contract Clauses](#contract-clauses) section). The accessors of each public property of the type, other than an indexer, and the `set` accessor of the indexer of a collection, that are declared by the type itself, are generated in the same way, as specified in the [Property Accessors](#property-accessors) section. For a modeled type, each of these members that its model doesn't declare is generated in the model if the model has the comment that asks for it (see the [Dafny Models](#dafny-models) section), and is otherwise added to `ExcludedMethods` in the manifest. Such a comment for a type that is not a modeled type of the manifest, or that is not a static class, is an error. If the declaration cannot be generated, because the translation library doesn't support the member, its signature or one of its types, the method is excluded: it is added to `ExcludedMethods` in the manifest, and the builder reports a warning that names it and gives the code of the unsupported feature. This applies, for example, to explicit interface implementations, and to operators and conversions. For each derivable class declared in a Dafny model, the `requires` and `ensures` clauses of its methods and framework functions without body, and of its constructors, are copied to `MemberClauses` in the manifest (see the [Derivable Classes](#derivable-classes) section).

   The builder generates no fields, and no protected members: the translation library doesn't use them (see the CAWD Framework section of the translation library specification). Events are not supported by the translation library, and are not generated.

   The following is informative. Whether a declaration can be generated depends on the framework description: a method with a parameter of a type that is not declared is excluded, and becomes generated when the type is added to the manifest source. Since the builder and the translation library use the same description, they always agree on the excluded methods.

5. Build the library with Dafny, from the generated files and the Dafny models (see the [Dafny Build](#dafny-build) section).
6. Write the manifest, and the audit report (see the [Audit Report](#audit-report) section).
7. Copy `CawdFramework.doo`, `CawdFramework.json` and `CawdFramework-Audit.md` to the `Resources` directory of the translation library project, in the solution. The path of the solution is given to the builder as its only command-line argument.

### Names

The names of the generated declarations are computed by the translation library, with the rules of the Identifiers section of its specification: the hash of the documentation comment ID of a type, with the `t_` prefix for the trait of a class, `c_` for its class and `i_` for an interface, and the hash of the signature of the root method of a method, with the `m_` prefix. The root method is computed with the base class and the interfaces declared in the manifest. The names are therefore the names that the translation library uses in the translated code, which refers to the same .NET symbols.

The signature of a declaration must be the exact signature of the .NET method: a declaration that differs, even by a parameter type or a `ref` marker, would have another hash, and would not be found by the translated code. This is why declarations are generated from the symbols of the reference assemblies, rather than written by hand. A Dafny model must follow the same rule. The builder checks that each method, function, predicate, lemma and constructor that a model declares in the declaration of a modeled type, such as its trait, its class, its datatype, or its newtype with a fixed name, such as `int32` or `rational`, has the name of a member of that type that the framework declares, of one of its framework functions, of an instance member that it inherits from a declared base type, which its class redeclares, or one of the fixed names `Elements` and `FromElements`. Otherwise this is an error (see the [Messages](#messages) section). The helpers of a model, such as a function that compares two versions, are declared outside the declarations of the types.

### Translation Library Services

The builder uses services of the translation library that are not part of its public API, and are made visible to the builder only, with the `InternalsVisibleTo` attribute. Their names and signatures are left to the implementation, since the builder and the translation library are released together. Given a symbol of a reference assembly, they give:
+ The name of a type, a method or a parameter.
+ The translation of a type.
+ Whether a method can throw, according to the rule of the Throwing Methods section of the translation library specification, including the resolution of inherited documentation (`InheritDoc`) in the contract catalog, and the combination of the inherited contracts with the contract of each member of the chain.
+ The `requires` and `ensures` clauses of a generated declaration, and its conditions that are not translated.

These rules depend on what the framework declares: the names of methods depend on their root methods, computed with the interfaces declared for their type, a parameter type can be translated only if it is declared, and whether a method can throw depends on the contract version of its assembly. In the translation library, they take a framework description as input, which holds the content of a framework manifest (see the CAWD Framework section of the translation library specification). The builder creates this description from the manifest source and from the contract versions it selected in step 2 of the [Operations](#operations) section, before the framework manifest exists, and passes it to the services. The translation library creates the same description from the framework manifest when it translates code, so that both apply the same rules to the same content.

A service that cannot translate what it is given returns an `Unsupported` object with the code of the unsupported feature, rather than throwing. The builder then excludes the method, as specified in step 4 of the [Operations](#operations) section.

The translation library uses the same services, at translation time, to generate the declarations of external types, the types of referenced assemblies that the contract catalog knows (see the Referenced Assemblies section of the translation library specification). These declarations follow the rules of this specification for generated declarations, with the differences stated there, so that a type has the same declaration whether the framework or the translation library generates it.

### Type Declarations

A declared class is translated to a trait and a class, and a declared interface to a trait, with the names given by the translation library and with the type parameters of the type, preceded by those of its containing types for a nested type, from the outermost, without bounds (see the [Type Parameter Constraints](#type-parameter-constraints) section). The trait extends `object`, the trait of the base class declared in the manifest, if any, and the traits of the interfaces declared in the manifest, with their type arguments. The declaration has no fields. An abstract class, a static class and an interface have no class.

Dafny requires a class to implement every method and function of the traits it extends, directly or indirectly, that has no body: a class that doesn't is rejected (`class 'c_List' does not implement trait method`). Since the methods of the framework have no body, the class of a declared type redeclares each of them: each instance method and function without body of its trait, of the traits of the base classes declared in the manifest, and of the traits of the declared interfaces, including those of Dafny models. A redeclaration has the same name, type parameters, parameters and return type as the declaration it implements, after substitution of the type arguments of the trait, the same clauses, no body, and the `{:axiom}` attribute, which tells Dafny that the absence of a body is intended. The redeclaration of a generated declaration is the following, with its `requires` clauses before the frame clause and its `ensures` clauses after it:

```text
method {:axiom} <<#name>><<typeParameters>>(<<parameters>>) returns (result: <<returnType>>)
    modifies (iset o: object {:nowarn} | true)
```

A method declared in several traits with the same name, such as a method of the type that implements a method of an interface, is redeclared once. A method or function that has a body in a Dafny model is inherited, and is not redeclared. Static methods and constructors are not inherited, and are declared only in their own type.

The following is informative. The translated code refers to a framework class through its trait (see the Types section of the translation library specification), and only creates instances with its Dafny constructors. A call through the trait reaches the redeclaration in the class, whose clauses are those of the trait, so Dafny verifies the call with the clauses of the method, including those of Dafny models.

### Exception Classes

The builder declares `System.Exception` and every public class of the reference assemblies that derives from it, directly or indirectly, such as `System.InvalidOperationException` or `System.IO.IOException`, whether a declared method documents it or not. This allows any `catch` clause on a .NET exception, and any exception class of the compilation that derives from a .NET exception class (see the Exception Classes section of the translation library specification).

These types are not written in the manifest source: the builder adds them to the framework description, and writes them in the framework manifest, with:
+ `BaseClass`: the base class of the type in .NET, or `null` for `System.Exception`.
+ `Interfaces`: empty. The interfaces of exception classes, such as `ISerializable`, are not needed.
+ `IsCollection`, `ElementsReadsNoState`, `IsModeled` and `HasDefault`: `false`, unless the manifest source lists the type with other values, for example to model it in a Dafny file.
+ `IsDerivable`: `true`, so that a class of the compilation can derive from any exception class.

An exception class is declared as any declared type (see the [Type Declarations](#type-declarations) section), without fields, as the translation library specification requires. An abstract exception class has a trait and no class. Its constructors and the accessors of its properties, such as `Message`, are generated as specified in the [Method Declarations](#method-declarations) and [Property Accessors](#property-accessors) sections, as the members of any declared type. A constructor or an accessor whose declaration cannot be generated is excluded, as any method.

Exception classes are derivable classes, and follow the rules of the [Derivable Classes](#derivable-classes) section.

### Derivable Classes

A class of the compilation can derive from a class declared in the framework only if the framework manifest marks it as derivable, with `IsDerivable`. The builder marks every exception class as derivable, and the manifest source can mark other classes, such as `System.Collections.Generic.Dictionary<TKey, TValue>`.

The Dafny class of a class of the compilation that derives from a derivable class redeclares, without body, the methods and functions of the framework that it inherits without body, with the frame clause, the `reads` clause of a function, and the `requires` and `ensures` clauses of their declaration in the Dafny model, and its constructors give no value to the fields of the framework class (see the Exception Classes section of the translation library specification). Dafny accepts the redeclaration of a member with the same clauses as its declaration, and rejects one whose postconditions don't imply those of the declaration. For this reason, a derivable class, and each of its base classes, which must be derivable too, must be declared without fields in its trait, whether it is generated or written in a Dafny model.

The translation library writes these redeclarations from the symbols of the class and from the manifest, without the text of the models: the builder copies the `requires` and `ensures` clauses of the methods and functions without body of the Dafny models of the derivable classes to `MemberClauses` in the manifest (see the [Framework Manifest](#framework-manifest) section). The methods and functions without body of the Dafny model of a derivable class must therefore have the form that it writes:
+ The `Elements` function of a collection has no body and no clause other than its `reads` clause, and is declared `function Elements(): BoundedSeq<<<elementType>>>`, followed by `reads this` unless `ElementsReadsNoState` is set. It guarantees the bound on the length of its result with a bounded sequence type, not with a postcondition (see the [Requirements of the Translation Library](#requirements-of-the-translation-library) section).
+ A method or a framework function without body has the type parameters, the parameters and the return values of a generated declaration, in the same order, with names of its choice (see the [Method Declarations](#method-declarations) section). A method has the frame clause of all methods, and a function is followed by `reads this` unless it reads no mutable state.
+ Its clauses are in the trait of the type, in the declaration of the member. Each clause begins on a new line with the keyword `requires` or `ensures`, and continues until the next line that begins with a keyword of a clause (`requires`, `ensures`, `modifies`, `reads` or `decreases`), or the end of the declaration. The builder joins the lines of a clause with single spaces.

The names of the model are not those of the translation library, which are hashes (see the Identifiers section of the translation library specification). In each clause, the builder replaces each name of a type parameter of the trait, of a type parameter of the member, of a parameter and of a named return value of the declaration with the name at the same position in the redeclaration that the translation library writes, or in the type arguments of the probe class for the type parameters of the trait. The clauses of the manifest therefore use the names of the translation library, which replaces the names of the type parameters of the trait with the type arguments of the base class of the derived class. Names are recognized as in the translation library (see the Exception Classes section of its specification). A trait that doesn't have as many type parameters as the class, or a declaration that doesn't have as many type parameters, parameters and named return values as its redeclaration, is an error.

A framework function of a derivable class can have a body, such as `get_Count`, which returns the length of `Elements()`: it is inherited, and not redeclared. The manifest tells which framework functions have a body (see the [Framework Manifest](#framework-manifest) section).

The constructors of a derivable class are in the class of its Dafny model, not in its trait. The translation library redeclares those with clauses as methods without body in a class of the compilation that derives from the derivable class, with the parameters that their clauses use, and calls them in its Dafny constructors, so that their postconditions hold after the creation (see the Exception Classes section of the translation library specification). The builder copies their `requires` and `ensures` clauses to `MemberClauses` as those of the methods, with the following differences:
+ A constructor has the parameters of a generated declaration, in the same order, with names of its choice, and its clauses follow its declaration in the class, in the form specified above.
+ In each clause, the builder replaces each name of a type parameter of the class, and of a parameter of the constructor, with the name at the same position in the type arguments of the probe class and in the generated declaration of the constructor, whose parameters have the names of the translation library.
+ A clause of a constructor must not use `old`: in the redeclaration, which is a method, `old` would give the state before its call, after the creation of the object, rather than the state before the creation. A clause that contains `old(` is an error of the builder.

Generated declarations have no field. The builder also writes their clauses to `MemberClauses`, with the names of the translation library, so that a class of the compilation that derives from a derivable class redeclares them. For the Dafny models, the builder checks them: for each derivable class declared in a Dafny model, it writes a probe class that derives from it, with the redeclarations that the translation library writes for a class of the compilation that derives from it, including the clauses of `MemberClauses` and the redeclarations of its constructors with clauses, and runs `dafny resolve --type-system-refresh` with the generated files, the models and the probe. A clause that refers to a name that the redeclaration doesn't declare doesn't resolve in the probe. An error is an error of the builder (see the [Messages](#messages) section), and the output of Dafny is copied to the standard error stream. The probe is not part of the library.

### Method Declarations

A method is declared in the trait of its type, without body, as a method of an interface in the translation library specification, with:
+ The name given by the translation library, and its type parameters, without bounds (see the [Type Parameter Constraints](#type-parameter-constraints) section), followed by the nullable forms of the type parameters, of the method or of its type, that its signature uses with the `?` annotation, and its parameters, translated by the translation library (see the Nullable Type Parameters section of the translation library specification). A method of a Dafny model has no nullable forms: the model represents `T?` its own way, for example as `T` for the parameters of `IComparer<T>.Compare`, and the translated calls give no type argument for it.
+ The return type, or the `Outcome` return type if the method can throw. For a method whose return type is a task type, such as `Task<TResult>`, this is its result type, as specified in the Asynchronous Code section of the translation library specification, and a method that uses a task type in another position is excluded.
+ The frame clause of all methods, `modifies (iset o: object {:nowarn} | true)`.

A method that overrides or implements a method of a base that the manifest declares for its type, the method that the computation of its root method follows (see the [Names](#names) section), is declared with the parameter types and the return type of that method, after substitution of the type arguments of the base, rather than with its own. If that method itself overrides or implements a method, the types are those of the first declaration, found the same way, and a method that follows several methods with the same first declaration takes its types. This applies to the declaration in the trait, and to the redeclaration in the class, including that of an inherited method. Dafny requires the same types, while .NET allows them to differ in their nullable annotations: for example, `StringComparer.GetHashCode(string)` implements `IEqualityComparer<string?>.GetHashCode(string?)`, and is declared with a parameter of type `string?`. Likewise, an override of `ToString` in an external type returns `string?`, as `object.ToString` does, even if its own type is `string`: nothing tells Dafny that its result is not `null`. A method that has several root methods is excluded.

A static method is declared with `static`. A constructor is declared in the class as a Dafny constructor without body, with the `{:axiom}` attribute, with the same clauses and the name of its Dafny constructor (`n_` prefix). A framework function is declared in a Dafny model, not generated.

A generated declaration has the clauses of its contract in the contract catalog, as specified in the [Contract Clauses](#contract-clauses) section. The exceptions documented by the contract are used only by the rule that decides whether the method can throw.

### Contract Clauses

A generated declaration has the `requires` and `ensures` clauses given by the preconditions and the postconditions of its contract in the contract catalog, whatever their `Source`. A Dafny model keeps the clauses it is written with: the builder adds nothing to it. A clause is written as specified in the Contract Clauses section of the translation library specification: the `requires` clauses before the frame clause, and the `ensures` clauses after it, each written `ensures result.Normal? ==> (<<condition>>)` if the method can throw.

#### Conditions of a Declaration

The contract of a method or an accessor is its effective contract, resolved as specified in the Throwing Methods section of the translation library specification, including the inherited documentation. When contracts are combined, the preconditions of a member, if it has any, replace those it inherits, and its postconditions are added to those it inherits, as specified in the *Inherited Contracts* section of the data model specification.

Dafny requires the preconditions of an override to be implied by those of the method it overrides, and its postconditions to imply those of that method. The methods that a method follows are those of the computation of its root method, and its first declaration is the one that gives its types (see the [Method Declarations](#method-declarations) section). The declaration in the trait, and the redeclaration in a class, have the following clauses:
+ The `requires` clauses are those of the effective contract of the method if it follows no method, and otherwise those that all the methods it follows directly have: Dafny accepts an override that requires less than the method it overrides.
+ The `ensures` clauses are those of all the methods that the method follows, and then its own, each clause once.
+ A precondition of a method that follows another one, and that is not one of the clauses above, gives no clause: a call through the followed method doesn't check it. It is listed as a condition not translated, unless it always holds.

The clauses of a followed method are used with the names of the parameters of the declaration at the same positions, and with the type arguments of its type. The builder computes the clauses of the framework, and lists them in `MemberClauses` of the manifest. The translation library takes the clauses of a member of the framework from the manifest, and computes only those of external types, so that an external type that overrides a method of the framework agrees with its declaration.

A constructor and a static method follow no method, and have the clauses of their own contract. A static method with an `ensures` clause has the `{:axiom}` attribute, as a redeclaration has.

#### Binding

A condition is C# text, and its member comes from a reference assembly and has no source. The condition is bound in a static method, the synthetic method, of a class generated for the type of the member, in a syntax tree added to a copy of a compilation that references its assembly: the compilation of the reference assemblies for the builder, and a translated compilation for the translation library. The class is `unsafe`, in a tree with `#nullable enable`, and the diagnostics of experimental members are ignored. Its warnings are ignored too, except those on the dereference of a value that can be `null` (see the [Well-Formed Clauses](#well-formed-clauses) section). All the conditions of the members of a type are bound in the same tree. The preconditions of a member are bound in one synthetic method, and its postconditions in another one, each condition in the statement `if (!(<<condition>>)) return false;`, so that C# knows what the first conditions guarantee to the next ones. The synthetic method has:
+ The type parameters of the type of the member, preceded by those of its containing types, and then those of the member, with their constraints.
+ For an instance member other than a constructor, a parameter that stands for `this`, whose type is the type of the member. The `this` keyword is replaced by a reference to it. A member used without `this` doesn't bind.
+ The parameters of the member, with their names, passed by value. An `out` parameter is declared only for a postcondition. The implicit parameter of a `set` accessor is named `value`.
+ For a postcondition of a member that returns a value, a parameter that stands for the `result` keyword, which is replaced by a reference to it. Its type is the return type of the member, or the result type of a task type. The `old` operator is parsed as specified in the C#V Extensions section of the translation library specification.

The types are the C# types of the member that states the condition, which can be another member, through inherited documentation or because the method follows it. The parameters are translated to those of the declaration at the same positions.

No namespace is imported: a condition names a type with its namespace, as in `result >= System.TimeSpan.Zero`, or with a keyword of C#.

The bound condition is translated as specified in the Conditions section of the translation library specification. For a method with a `ref` parameter, a precondition uses its incoming value, and a postcondition its final value.

A condition that always holds, such as `name is not null` for a parameter whose type cannot be `null`, gives no clause.

#### Well-Formed Clauses

Dafny checks that each clause is well-formed, including those of a declaration without body: an operation of a clause must not overflow, dereference `null` or call a function whose precondition is not met. In a contract with source, Dafny reports an error to the developer. A clause of the catalog must not give such an error:
+ The operators `+`, `-`, `*` and unary `-` on integer types are translated to operations on `int`, the unbounded integers of Dafny, whose operands are converted with `as int`, and so are both sides of a comparison of their result. For example, `offset + count <= buffer.Length` is translated to `<<offset>> as int + <<count>> as int <= <<length>> as int`: the condition of the documentation is about the exact sum, not one that overflows. An exact result used elsewhere than in a comparison or in another of these operators is not supported.
+ A condition where C# reports that a value that can be `null` is dereferenced (CS8602 and CS8629) is not translated, nor a condition that uses a parameter whose C# type excludes `null` while its type in the declaration, that of the first declaration, allows it. The other warnings are ignored, even in a project that reports warnings as errors.
+ A condition that contains a division, a remainder, an element access, an explicit conversion to an integer type that C# would not apply implicitly, such as `(int)` for a `long` but not `(long)` for an `int`, or a call of a framework function that has a `requires` clause, which the manifest lists with `HasPrecondition`, is not translated.

#### Conditions Not Translated

A condition that cannot be translated gives no clause, and the declaration keeps its other clauses. This is the case of a condition that:
+ Doesn't parse, or doesn't bind without error. A comparison of a value type with `null` is an example, such as `buffer is not null` for a `Span<char>`: such a condition always holds.
+ Is not supported by the translation library, such as a condition that reads a property whose `get` accessor is declared as a method.
+ Uses a type that is not resolved, or a member that is not declared.
+ Would give a clause that may not be well-formed, as specified above.
+ Uses `result` in a method that returns a task type without result.
+ Belongs to a declaration that is a function, and calls a function that is neither a framework function nor, in a postcondition, the declared function itself. Two functions whose clauses call each other don't terminate for Dafny.
+ Belongs to a function that reads no mutable state, and reads mutable state.

A declaration is never excluded because of its contract. The types that a condition uses are dependencies of the declaration only if the condition is translated.

The builder lists the conditions not translated in the audit report (see the [Audit Report](#audit-report) section), except those that compare a value type with `null`. The translation library gives no message for those of an external type.

#### Results That Cannot Be Null

If a generated declaration has a return type that can be `null`, because its first declaration has one, while the C# return type of the method is a reference type declared not to be `null`, the declaration has the clause `ensures result != null`, written `ensures result.Normal? ==> result.value != null` if the method can throw. The clause comes before the clauses of the contract. For a method that returns a task type, the result types of the tasks are compared. A return type without nullable information, from an assembly compiled without nullable annotations, gives no clause.

For example, `Stopwatch.ToString()` returns `string`, and overrides `object.ToString()`, which returns `string?`: `string s = stopwatch.ToString();` is verified with this clause.

#### Informative

The following is informative:
+ The clauses of generated declarations are trusted, as those of the models are: Dafny checks the preconditions at each call, and relies on the postconditions. A wrong postcondition in the catalog can make the verification unsound. A missing precondition cannot make Dafny reject valid code: the call is only not checked.
+ An exception whose condition is a precondition is no longer an outcome of the method: a call that doesn't meet the precondition is an error, including in a `try` statement that catches the exception.
+ In the catalog of .NET 10, all 6,792 preconditions are inferred by `adpt` from the documentation of the exceptions `ArgumentNullException`, `ArgumentOutOfRangeException` and `ArgumentException`, and there is no postcondition. A prototype of the binding found the member of 6,722 of them in the reference assemblies, and 6,620 of these conditions bind. Of the other 102, 57 use an experimental type, whose diagnostic is disabled above, and 45 compare a value type with `null`. Binding all of them takes about 4 seconds.
+ 220 of these conditions are those of generated declarations. 23 of them are conditions of a method that follows one without the same condition: all of them are null checks, one of which also excludes `null` elements.

### Type Parameter Constraints

The `where` constraints of the type parameters of a declared type or of a generated method are not translated: the generated declarations have no bounds, whatever the constraints, including those that the translation library doesn't support, such as `struct`, `unmanaged` or `new()`, and those that don't follow its restriction on bounds with bases. A type or a method is therefore never excluded because of its constraints.

The following is informative. This is sound because the generated declarations have no body, in which a bound could be used, and because the C# compiler has already checked that the type arguments of the translated code satisfy the constraints. A Dafny model can declare bounds, but a type parameter of a framework method that is the root method of a method of the compilation must have none, since the translation library gives no bounds to the type parameters of such a method (see the Method section of the translation library specification).

### Property Accessors

The documentation of a property is written under its `P:` member, and not under its accessors. The contract catalog has no entry for accessors: it gives the contract of each accessor in the entry of its property, obtained with `TryGetPropertyContract` and the documentation comment ID of the property without its `P:` prefix, as the `GetterContract` and `SetterContract` members of a `PropertyContract` object. So that the properties of the declared types can be used, the builder declares the accessors of each public property, other than an indexer, whether the catalog has an entry for the property or not. Each accessor is declared as any method, and whether it can throw is decided by the contract of the accessor in the entry of its property, resolved as specified in the Throwing Methods section of the translation library specification. An accessor whose property has no entry, or whose contract member is `null`, cannot throw, and its return type is not an `Outcome`.

The `get` accessor of an indexer is declared only as a framework function. The `set` accessor of an indexer of a collection, such as `Dictionary<TKey, TValue>`, is declared as the accessors of a property are, so that the translated code can assign an element (see the Expression Statement section of the translation library specification).

The translation library applies the same rules (see the CAWD Framework and Throwing Methods sections of its specification). A `get` accessor that the manifest lists as a framework function is declared in a Dafny model, as any framework function. An accessor whose declaration cannot be generated is excluded, as any method.

The clauses of an accessor are those of its contract in the entry of its property (see the [Contract Clauses](#contract-clauses) section).

The following is informative. A `get` accessor declared as a method cannot be used in a contract, including in the conditions of the catalog. If an accessor whose property the catalog doesn't document throws in .NET, for example `IEnumerator<T>.Current` before the first call of `MoveNext`, its callers are verified as if it returned normally.

### Dafny Build

The library is built with the Dafny version and the options that the translation library specification requires of its clients: Dafny 4.11, with the `--type-system-refresh` option. Dafny records them in the `.doo` file, and checks at verification time that the client uses compatible options.

The builder runs the `dafny` command, found in the directories of the `PATH` environment variable. It first runs `dafny --version`: if the command cannot be run, or if the version doesn't begin with `4.11.`, this is an error. It then runs:

```text
dafny build --type-system-refresh --target lib --output <temporary>/CawdFramework.doo <files>
```

Here `<temporary>` is the temporary directory of the [Output Files](#output-files) section, and `<files>` are the generated files and the Dafny models, in the order given in that section. Dafny also creates a `CawdFramework-lib` directory next to the library, which is not used.

The arguments that follow the command, here `build`, are passed in a response file, so that the length of the command line doesn't depend on the number of files: the builder writes them to `<temporary>/<command>.rsp`, one per line, each in double quotes, since Dafny splits the lines of a response file at spaces, and runs `dafny <command> @<temporary>/<command>.rsp`. The `dafny resolve` command of the derivable classes check (see the [Derivable Classes](#derivable-classes) section) is run in the same way.

All the declarations of the framework, generated or written in a Dafny model, are in the default module of Dafny: a Dafny model must not declare a module. The translated code uses the names of the framework without a module prefix, and is in the default module too.

Building the library verifies the Dafny models. Generated declarations have no body and no contract, and there is nothing to verify in them. An error reported by Dafny is an error of the builder, and the output of Dafny is copied to the standard error stream.

### Output Files

The builder writes its files in a new temporary directory, created in the temporary directory of the user with a random name, and deleted when the builder ends, whether it succeeds or not:
+ For each declared type that is not modeled, a file named after the trait of the type, such as `t_xxx.dfy` for a class or `i_xxx.dfy` for an interface, where `xxx` stands for the hash, which contains the declaration of the type and of its generated members.
+ A copy of each Dafny model, with the path of its resource, such as `System.Runtime/String.dfy`.
+ `CawdFramework.doo`, built by Dafny, `CawdFramework.json`, the manifest, and `CawdFramework-Audit.md`, the audit report.

The output of the builder is deterministic: two builds with the same inputs give the same files. For this purpose:
+ Types are processed in the ordinal order of their documentation comment IDs, and members in the ordinal order of theirs.
+ The files are given to Dafny in the ordinal order of their paths in the temporary directory.
+ The arrays of the manifest are sorted in the ordinal order of their `Id` member, or of their value for `ExcludedMethods`, and `Assemblies` in the ordinal order of the assembly names.
+ The manifest is written in UTF-8 without byte order mark, indented with 2 spaces, with Windows line endings.
+ The audit report is written in UTF-8 without byte order mark, with Windows line endings, and lists its types in the ordinal order of their documentation comment IDs.

### Audit Report

A .NET type that the framework doesn't declare is translated as an external type if the contract catalog knows its assembly (see the Referenced Assemblies section of the translation library specification). Its declarations are generated by the same services as those of a declared type that is not modeled, so the framework is better only where the manifest source or a Dafny model adds something: a collection, framework functions, a derivable class, a model, or the choice of the declared bases. The audit report lists the types that would benefit from one of these. It is reviewed, not applied: a type found worth it is added to the manifest source, and the others are left to the contract catalog. Since the builder runs whenever the reference pack changes, the report is updated with each version of .NET, and its changes can be reviewed in the committed file.

The audited types are the public types of the reference assemblies, not those of the external assemblies, including the public types nested in them, that are not delegates, and that the translation library resolves as external types, or would resolve as external types if they were not ref structs. The builder decides it with the services of the translation library, with the framework description of the manifest and a session that doesn't build the framework, so that the .NET assemblies can be external: a type without source, that is not a built-in type such as `int`, that the framework doesn't declare, including the exception classes, and whose assembly has a contract version in the catalog.

The report flags each audited type that meets one of the following criteria, in the section of each criterion it meets:
+ **Collections**: a type that is not a ref struct, and that implements `System.Collections.Generic.IEnumerable<T>`. Declared as a collection, it supports the `foreach` statement and gets an `Elements` function.
+ **Derivable Classes**: an abstract class, that is not static, with a public or protected constructor. A class of the compilation can derive from it only if the framework declares it as derivable.
+ **Readonly Structures**: a readonly structure that is not a ref struct. It is a value-like type, whose members are candidates for framework functions or for a Dafny model. This criterion is a heuristic, and the review of these types needs judgment.
+ **Ref Structs**: a ref struct, which the translation library doesn't support as an external type. It is listed because the framework is its only way to be supported.

An accepted type of the manifest source is not flagged, whatever criteria it meets. The report counts the audited types that are accepted, and lists in a last section the accepted types that it would not flag anyway: those that are not audited, for example because a new version of .NET changed them, and those that meet no criterion. They can be removed from the list.

The report also lists the conditions of the contract catalog that give no clause in the generated declarations (see the [Conditions Not Translated](#conditions-not-translated) section), in the ordinal order of the documentation comment IDs of their members, then in the order of the catalog, each with the reason.

The report is a Markdown file, with the following content, where each section lists its types in the ordinal order of their documentation comment IDs, each type is written in a code span delimited by two backquotes, since a documentation comment ID can contain a backquote, and a section without type has the line `None.` instead of its list:

```text
# CAWD Framework Audit

Reference pack: <reference pack version>
Contract catalog: <catalog version>
Audited types: <number of audited types>
Accepted types: <number of audited types that are accepted>
Flagged types: <number of audited types that meet at least one criterion and are not accepted>

## Collections (<number of types of the section>)

- `` <documentation comment ID> `` (<assembly name>)

## Derivable Classes (<number>)

...

## Readonly Structures (<number>)

...

## Ref Structs (<number>)

...

## Accepted Types Not Flagged (<number>)

- `` <documentation comment ID> ``

## Conditions Not Translated (<number>)

- `` <documentation comment ID> ``: `` <condition> `` (<reason>)
```

## Messages

The builder writes its messages on the standard error stream, one message per line. An error message begins with `error: `, and a warning message with `warning: `. The messages are:

| Kind | Message |
| ---- | ------- |
| Error | `Usage: CawdFrameworkBuilder <solution directory>` |
| Error | `The manifest source is not valid: <detail>` |
| Error | `Unknown documentation comment ID in the manifest source: <id>` |
| Error | `Type listed more than once in the manifest source: <id>` |
| Error | `Accepted type listed more than once in the manifest source: <id>` |
| Error | `Accepted type declared in the framework: <id>` |
| Error | `Accepted type without reason in the manifest source: <id>` |
| Error | `'<base>' is not a base of '<id>' in .NET` |
| Error | `'<name>' in '<model>' is not the name of a member of '<id>'` |
| Error | `External assembly listed more than once in the manifest source: <assembly>` |
| Error | `'<id>' is in '<assembly>', which is neither a reference assembly nor an external assembly of the manifest source` |
| Error | `Version <version> of the external assembly '<assembly>' is not listed in the manifest source` |
| Error | `The reference assemblies were not found in '<path>'` |
| Error | `The external assembly was not found at '<path>'` |
| Error | `Dafny cannot be run: <detail>` |
| Error | `Dafny 4.11 is required, found <version>` |
| Error | `Dafny reported errors when building the framework` |
| Error | `The Dafny models of the derivable classes don't declare the members that the translation library redeclares` |
| Error | `The declaration of '<name>' in '<model>' doesn't have the type parameters, the parameters and the return values that the translation library redeclares` |
| Error | `The files cannot be copied to '<path>': <detail>` |
| Warning | `'<id>' is excluded: <message>` |

Here `<id>` is a documentation comment ID, `<name>` a name declared in a Dafny model, `<model>` the path of the resource of the model, such as `System.Runtime/String.dfy`, `<assembly>` the name of an assembly, such as `MpfrDotNet`, `<version>` the version of a loaded assembly, in four parts, `<detail>` the message of the exception or a description of the problem, and `<message>` the message of the `Unsupported` object returned by the translation library, which begins with the code of the unsupported feature.

The exit code of the builder is:
+ 0 if the framework is built, with or without warnings.
+ 1 for an error in the command line, in the manifest source or in a Dafny model.
+ 2 for an error of the environment: reference assemblies or external assembly not found, Dafny that cannot be run or has the wrong version, files that cannot be copied.
+ 3 if Dafny reports errors when building the library.

## Embedding in the Translation Library

The two files of the framework are embedded resources of the translation library. This creates a cycle between the two projects: the builder uses the services of the translation library to generate the framework, and the translation library embeds the output of the builder. The cycle is broken by committing the generated files:
+ `CawdFramework.doo` and `CawdFramework.json` are committed in the `Resources` directory of the translation library project, as generated files. The translation library is built with the committed files, and doesn't run the builder. `CawdFramework-Audit.md` is committed next to them, and is not embedded.
+ The builder is run on demand, against the current translation library, whenever an input of the framework changes: the rules of the translation library, the contract catalog package, the reference pack, the manifest source or the Dafny models. Its output replaces the committed files.
+ The continuous integration runs the builder, and compares its output with the committed files. If they differ, the build fails: the committed framework is out of date. The comparison relies on the determinism of the builder (see the [Output Files](#output-files) section).
+ Before the first run of the builder, there are no committed files. The two resources are therefore optional in the translation library project: each is included only if its file exists, and the project builds without them. The translation library then reports the missing framework at run time, as specified in its Factory and `OpenFrameworkLibrary` sections. The builder doesn't need them: it uses the internal services of the translation library, not `TranslatorFactory`, and creates its framework description from its manifest source. The first framework is therefore obtained by building the solution, running the builder, and building the translation library again.

The following is informative. Since the framework is part of the translation library, a client cannot use a framework that doesn't match its version of the translation library. The only version that can still differ is that of the contract catalog package, which the translation library checks when a translator is created (see The Factory section of the translation library specification).

## Tests

The tests of the builder check, in addition to the rules of this specification:
+ That two builds with the same inputs give the same files.
+ That the manifest can be read by the translation library, which creates the same framework description from it as the builder.
+ That the audit report flags the types that meet each criterion, and only audited types: not the declared types, the built-in types or the delegates. That it doesn't flag the accepted types, and lists those that it would not flag anyway.
+ That Dafny proves, with the built library, what the models of the floating-point, decimal and exact rational types state, and doesn't prove what they don't, such as a division by a value that can be zero.
+ That the conditions of the contracts of `System.Math` and `System.MathF`, compiled as C#, are true for the methods of .NET, with special and random arguments, that a call that meets the preconditions doesn't throw, and that a framework function doesn't depend on the sign of zero.
+ A reference program, a test resource that uses `List<T>`, `string`, arrays, exceptions and a `lock` statement, is translated with the translation library, using the built framework, and verified by Dafny with the built library given with the `--library` option, without errors.

## Framework Manifest

The framework manifest, `CawdFramework.json`, is a JSON file read by the translation library. The root is an object with the following properties:

| Property | Type | Content |
| -------- | ---- | ------- |
| `CatalogVersion` | String | The version of the contract catalog package used to build the framework, such as `1.0.3`. |
| `ReferencePackVersion` | String | The version of the `Microsoft.NETCore.App.Ref` package whose reference assemblies were used, such as `10.0.0`. |
| `RuntimeAssemblies` | Array of strings | The names of the reference assemblies of that package, sorted with ordinal comparison, such as `System.Runtime`. The builder never resolves the types of these assemblies as external types: a type of these assemblies that the framework doesn't declare is not resolved, and the methods that use it are excluded. The translation library resolves such a type as an external type if the contract catalog knows its assembly (see the Referenced Assemblies section of the translation library specification). |
| `ExternalAssemblies` | Array | The external assemblies, which are not in the reference pack and contain declared types, as objects described below, sorted by `Name` with ordinal comparison, as listed in the manifest source (see the [External Assemblies](#external-assemblies) section). |
| `Assemblies` | Array | For each assembly that contains a declared type, an object with `Name`, the assembly name, and `ContractVersion`, the contract version selected for it, in four parts, or `null` if it has no contracts. |
| `Types` | Array | The declared types, as objects described below. |
| `Functions` | Array | The framework functions, as objects described below. |
| `MemberClauses` | Array | The `requires` and `ensures` clauses of the methods and framework functions without body, and of the constructors, of the derivable classes, from their Dafny models, and those of all the generated declarations, as objects described below, sorted by `Id` with ordinal comparison. A member without such a clause is not listed. |
| `ExcludedMethods` | Array of strings | The documentation comment IDs of the public methods, constructors and accessors of the declared types that are not declared: those whose declaration cannot be generated, and those of a modeled type that its model neither declares nor asks for. |

Each element of `ExternalAssemblies` is an object with:

| Property | Type | Content |
| -------- | ---- | ------- |
| `Name` | String | The name of the assembly, such as `MpfrDotNet`. |
| `Versions` | Array of strings | The versions of the assembly that the declarations of its types are valid for, in four parts, such as `1.1.1.18`. |

Each element of `Types` is an object with:

| Property | Type | Content |
| -------- | ---- | ------- |
| `Id` | String | The documentation comment ID of the type, such as ``T:System.Collections.Generic.List`1``. |
| `Assembly` | String | The name of the reference assembly or of the external assembly that contains the type, such as `System.Collections`, computed by the builder. The translation library queries the contract catalog for the methods of the type with this name, whatever assembly contains the type in the translated compilation. It is one of the names of `Assemblies`. |
| `BaseClass` | String or `null` | The base class declared for the type, as a type reference in the format of documentation comment IDs, such as ``System.Collections.Generic.Comparer{`0}``, or `null` if the framework declares none. |
| `Interfaces` | Array of strings | The interfaces declared for the type, as type references, such as ``System.Collections.Generic.IReadOnlyList{`0}``. |
| `IsCollection` | Boolean | Whether the type is a collection, with an `Elements` function. |
| `ElementsReadsNoState` | Boolean | Whether the `Elements` function of a collection reads no mutable state, so that a lambda can use it. It is then declared without `reads` clause. Always `false` if `IsCollection` is `false`. |
| `IsDerivable` | Boolean | Whether a class of the compilation can derive from the class (see the [Derivable Classes](#derivable-classes) section). Always `false` for a type that is not a class. |
| `IsModeled` | Boolean | Whether the trait of the type is declared in a Dafny model. |
| `HasDefault` | Boolean | Whether a readonly structure declared in a Dafny model has a default value, which is the constructor of its datatype without fields, named with the `y_` prefix (see the Readonly Structures section of the translation library specification). Always `false` for a type that is not a readonly structure. |

Each element of `Functions` is an object with:

| Property | Type | Content |
| -------- | ---- | ------- |
| `Id` | String | The documentation comment ID of the method or accessor, such as `M:System.String.Substring(System.Int32,System.Int32)`. |
| `ReadsNoState` | Boolean | Whether the function reads no mutable state, so that a lambda can call it. |
| `HasBody` | Boolean | Whether the declaration of the function in its Dafny model has a body, computed by the builder. A class of the compilation that derives from a derivable class redeclares its functions without body (see the [Derivable Classes](#derivable-classes) section). |
| `HasPrecondition` | Boolean | Whether the declaration of the function in its Dafny model has a `requires` clause, computed by the builder. A condition of the contract catalog doesn't call such a function (see the [Well-Formed Clauses](#well-formed-clauses) section). |

Each element of `MemberClauses` is an object with:

| Property | Type | Content |
| -------- | ---- | ------- |
| `Id` | String | The documentation comment ID of the method, accessor or constructor, such as ``M:System.Collections.Generic.List`1.Add(`0)``. |
| `Clauses` | Array of strings | The clauses of its declaration in its trait, or in the class for a constructor, in the order of the declaration, each on a single line and beginning with `requires` or `ensures`, with the names of the translation library (see the [Derivable Classes](#derivable-classes) section), such as `ensures Elements() == old(Elements()) + [p_ccf225ee86a7460b]`. |

Property names are case-sensitive. A missing property, a property that is not listed above, and a value of the wrong type are errors.

## Requirements of the Translation Library

The following list gathers the declarations that the translation library specification requires of the framework, with the section of that specification that describes them. The builder must provide all of them, in Dafny models or by generation:
+ The integer types `int8`, `uint8`, `int16`, `uint16`, `int32`, `uint32`, `int64` and `uint64`, and `char16` (Types).
+ `System.String`, with a `const` field of type `seq<char16>` bounded in length, `StringLiteral`, and the framework functions `op_Equality`, `op_Inequality`, `Concat(System.String,System.String)`, `get_Chars(System.Int32)`, `get_Length`, `Substring(System.Int32)`, `Substring(System.Int32,System.Int32)` and `Elements` (Strings, Interpolated Strings, Ranges and Indices From the End). `IndexOf(System.Char,System.Int32)`, whose start index out of range is a precondition, gives the first ordinal position from the start index, and `Trim` gives the characters without the leading and trailing white space, which `IsWhiteSpaceCharacter` defines as `char.IsWhiteSpace` does: U+0009 to U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F and U+3000. Both are framework functions that read no mutable state, with recursive definitions that Dafny can evaluate on literals. `Substring` must have the preconditions of its .NET contract on its arguments. The bound on the length of a string is an axiom: a concatenation that would exceed it throws `OutOfMemoryException` in C#, and the axiom treats it as an exit with an exception.
+ `ArrayLength` (Array Length), and `ArrayElements`, the elements of an array as a `BoundedSeq<T>` (Read-Only Methods).
+ `FrozenDictionaryOf<TKey, TValue>(keys: seq<TKey>, values: seq<TValue>)`, a method without body that requires sequences of the same length and returns an `Outcome` of the trait of `FrozenDictionary<TKey, TValue>`, which, when it is normal, is a new dictionary with as many elements as keys, whose `ContainsKey` is true for each key, and which is an exception exit only for at least two keys, and `FrozenSetOf<T>(items: seq<T>)`, a method without body that returns a new `FrozenSet<T>`, with at most as many elements as items, at least one if there are items, whose `Contains` is true for each item (Frozen Collections).
+ `IntegerText(n: int)`, a function without body that returns a string, for the integer holes of interpolated strings (Interpolated Strings). It ensures that the characters of the result are the ASCII digits of *n* in base 10, without leading zeros, for a non-negative *n*, given by the recursive function `DecimalText`, with the attribute `{:fuel 5}`, and, for a negative *n*, that they end with the digits of -*n*. The negative sign of the current culture is not specified. It reads no mutable state.
+ `BoundedSeq<T>`, the subset type of the sequences whose length is less than 2<sup>31</sup>, used by the `Elements` function of derivable collections (Exception Classes), and as the type of the sequence parameters of the translated methods (Sequence Parameters in the Translation Library specification).
+ `Outcome`, `System.Exception` and the exception classes, without fields (Exceptions).
+ `Nullable` (Nullable Value Types).
+ `rational` and `integer`, the newtypes of `MpirDotNet.mpq_t` and `MpirDotNet.mpz_t`, with their members (see the [Exact Rationals](#exact-rationals) section).
+ `System.IDisposable` (Using Statement), `System.Threading.Monitor` and `System.Threading.Lock` (Lock Statement).
+ `Interleave()`, a method without parameters and without contracts, with the frame clause of all methods and an empty body, so that Dafny forgets what it knew about the fields of objects after a call of it (Asynchronous Code).
+ The action types, `System.Action` and `System.Action<T1, ..., Tn>` for *n* from 1 to 16, `System.Predicate<T>` and `System.Comparison<T>`, each as a trait with the names of a class, listed in the manifest source as modeled types, with a single method, `Invoke`, whose parameters have the names and the types of the parameters of `Invoke` in .NET, whose result is that of `Invoke` in .NET, `bool` for `Predicate<T>` and `int32` for `Comparison<T>`, and none for the action types, without contract, with the frame clause of all methods (Delegate Types). Their other members, such as `BeginInvoke`, are excluded. The method `Sort(System.Comparison{`0})` of `List<T>`, whose elements after the call are a permutation of those before, as multisets, and have the same length: the order for the comparison cannot be stated, since `Invoke` is a method, and the `ArgumentException` that .NET throws for an inconsistent comparison is assumed not to happen. `Cell<T>`, a class with a mutable field `Value: T` and a constructor with a parameter `value: T` that ensures `Value == value` (Lambdas).
+ The collections, with `Elements`, such as `List<T>`, and `KeyValuePair<TKey, TValue>` as a readonly structure (Foreach Statement, Readonly Structures). Each `Elements` function must guarantee that the length of the sequence it returns is less than 2<sup>31</sup>, with a postcondition such as `ensures |Elements()| < 0x8000_0000` or with a bounded sequence type, as for `System.String`: a .NET collection cannot have more elements, and without this guarantee Dafny could not exclude the overflow of a counter of elements in a `foreach` statement. A derivable collection uses a bounded sequence type (see the [Derivable Classes](#derivable-classes) section). The methods of `List<T>` that compare elements with `EqualityComparer<T>.Default`, which Dafny doesn't know, state only the shape of their result: `Contains` and `IndexOf` leave the list unchanged, `IndexOf` returns -1 or an index of the list, and `Remove` either removes the element at one index, which is not known, and returns `true`, or leaves the list unchanged and returns `false`. The parameter of the method `AddRange(System.Collections.Generic.IEnumerable{`0})` of `List<T>` has the type `seq<T>`, the elements of the argument at the time of the call, which are added at the end of the list (Copied Sequences).
+ `System.ReadOnlySpan<T>`, as a modeled readonly structure that is a collection, with `HasDefault`, whose datatype has the default constructor, an empty span, and the constructors `SpanOverSequence(Items: seq<T>)` and `SpanOverArray(Array: array<T>, Start: int, Count: int)`, the predicate `Valid()`, which states that the range of a span over an array is in the array and that a span has fewer than 2<sup>31</sup> elements, and reads no mutable state, the function `Objects()`, which gives `{Array}` for a span over an array and the empty set otherwise, and the subset type `e_<<#hash>><T>` of the valid values, whose witness is the default value (Spans). `Elements` requires `Valid()` and reads `Objects()`, and the manifest source lists the type without `ElementsReadsNoState`. The static functions `FromElements`, `FromArray(a: array?<T>)` and `FromString(s)`, with a parameter of the nullable string type, return the subset type, and give the default value for a `null` array or string. The framework functions `get_Length`, `get_IsEmpty`, `Slice(System.Int32)` and `Slice(System.Int32,System.Int32)` read no mutable state, `get_Item(System.Int32)` reads `Objects()`, and all of them require `Valid()`. The exceptions of `get_Item` and `Slice` for arguments out of range are preconditions. `ToArray` is a method whose result is a new array with the elements of the span. A member of another type whose signature uses `ReadOnlySpan<T>` is declared as any other member, since the type can be translated. `System.MemoryExtensions` is a modeled static class, with the framework functions `AsSpan(System.String)`, which reads no mutable state, `ContainsAnyExcept``1(System.ReadOnlySpan{``0},``0)`, with a recursive body that compares the elements with the equality of Dafny, and `ContainsAnyExceptInRange``1(System.ReadOnlySpan{``0},``0,``0)`, without body, since the order of its type parameter is not known to Dafny, which both read the objects of the span. `ImmutableArray<T>.AsSpan` is a framework function that reads no mutable state, whose result is a span over the elements.
+ For a collection that is a readonly structure, such as `ImmutableArray<T>`, the static function `FromElements`, with one parameter of type `seq<T>` and no precondition, whose result has these elements, in order, as `Elements()` (Spread Elements).
+ `LinqWhere<T>(s: seq<T>, p: T -> bool): seq<T>`, with a body, whose result has the elements of *s* for which *p* is true, in order, `LinqSelect<T, R>(s: seq<T>, f: T -> R): seq<R>`, with a body, whose result has the results of *f* on the elements of *s*, in order, `LinqReverse<T>(s: seq<T>): seq<T>`, with a body, whose result has the elements of *s* in reverse order, `LinqClamp(n: int32, length: int): int`, with a body, `LinqSumInt32(s: seq<int32>): int32` and `LinqSumInt64(s: seq<int64>): int64`, with a body, whose precondition states that the sum of the positive elements and the sum of the negative elements of *s* are in the range of the result, and `LinqMaxByInt32<T>(s: seq<T>, k: T -> int32): T` and `LinqMaxByInt64<T>(s: seq<T>, k: T -> int64): T`, with a body, whose result is the first element of *s*, not empty, with the largest key (LINQ). `LinqAggregate<T, A>(s: seq<T>, seed: A, f: (A, T) -> A): A`, with a body, folds *s* from the left, and `LinqReduce<T>(s: seq<T>, f: (T, T) -> T): T`, with a body, whose precondition states that *s* is not empty, folds it from its first element. The recursive functions of `Sum`, `MaxBy` and `Aggregate` have the attribute `{:fuel 5}`, so that Dafny can evaluate them on the elements of a short collection. None of them reads mutable state.
+ For each integer type *t* from `int8` to `uint64`, the functions `BitAnd_<<t>>`, `BitOr_<<t>>`, `BitXor_<<t>>` and `BitNot_<<t>>`, with bodies that compute the C# operators `&`, `|`, `^` and `~` on the two's complement representation of their operands, through the bitvector type of the same number of bits (Bitwise Operators on Enums, Bitwise and Shift Operators). They read no mutable state and have no precondition.
+ For `int32`, `uint32`, `int64` and `uint64`, the functions `ShiftLeft_<<t>>`, `ShiftRight_<<t>>` and `UnsignedShiftRight_<<t>>`, with a parameter `count` of type `int32`, and with bodies that compute the C# operators `<<`, `>>` and `>>>`: the count masked to its 5 or 6 low-order bits, the bits shifted out discarded, and copies of the sign bit shifted in by `>>` for a signed type (Bitwise and Shift Operators). They read no mutable state and have no precondition.
+ For each integer type *t* from `int8` to `uint64`, and for `char16`, the function `Wrap_<<t>>(x: int): <<t>>`, with a body that gives the value of *t* equal to *x* modulo 2<sup>n</sup>, where *n* is the number of bits of *t* (Checked and Unchecked Expressions). It reads no mutable state and has no precondition.

The following types form the first wave of .NET types that the manifest source declares, so that the code of the C#V projects can be translated. They are not required by the translation library, which works with any content of the manifest, but they determine what code can be translated:
+ `System.Collections.Immutable.ImmutableArray<T>`, as a readonly structure that is a collection, with `ElementsReadsNoState`, `FromElements`, and the framework functions `get_IsDefault`, `get_Length`, `get_Item(System.Int32)`, `SetItem(System.Int32,`0)` and `Add(`0)`, which read no mutable state, so that they can be used in lambdas, in invariants and in the equality functions of records. `FromElements` ensures that its result is not the default value, and that its elements are those of its parameter. Its default value, whose `IsDefault` is true, is not equal to the result of `FromElements([])`. It is the constructor of the datatype without fields, and the manifest source lists the type with `HasDefault`. C# throws `NullReferenceException` when the default value is enumerated or its length is read, so `Elements`, `get_Length` and `get_Item(System.Int32)` have the precondition that the value is not the default value, and Dafny reports an error where it cannot prove it.
+ In the datatype of `System.Collections.Immutable.ImmutableArray<T>`, the static method `ToReadOnlyList`, with one parameter of the type of the datatype, that returns an `IReadOnlyList<T>` (Collection Structure Conversions). Its precondition is that the array is not the default value, and its postcondition that `Elements()` of the result is `Elements()` of the array. It modifies nothing, and doesn't state that the result is a new object. The result is an instance of `ImmutableArrayBox<T>`, a class with a fixed name, for the framework only, that extends the trait of `IReadOnlyList<T>`, holds the elements in a `const` field, and gives a body to the functions of the trait, so that `ToReadOnlyList` is verified and not trusted.
+ `System.Collections.Generic.Dictionary<TKey, TValue>`, as a derivable collection of `KeyValuePair<TKey, TValue>` elements, and `System.Collections.Generic.HashSet<T>`, as a derivable collection whose `Contains` is a framework function, as is `Contains` of `IReadOnlySet<T>` and of the other sets that implement it. The comparer of a dictionary or of a set is not known to Dafny: the clauses of their models state which keys or elements they contain with `ContainsKey` or `Contains`, never with the equality of Dafny. The `get` accessor of the indexer of `Dictionary<TKey, TValue>`, `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>` and `OrderedDictionary<TKey, TValue>`, `get_Item(`0)`, is a framework function that reads the dictionary: `KeyNotFoundException`, thrown for a key that the dictionary doesn't contain, is a precondition, `ContainsKey(key)`. The methods state the values of the keys with `get_Item`: `set_Item`, `Add` and `TryAdd` give the value of the key they set, `TryGetValue` returns the value of `get_Item`, and the value of a key that a method doesn't change is kept, which, since the comparer is not known, holds for every key only when the method adds no key equal to one of them. A method that changes the value at an index, `SetAt(System.Int32,`1)` of `OrderedDictionary` and `SetValueAtIndex` of `SortedList`, keeps no value, and `SetAt(System.Int32,`0,`1)`, which replaces a key, gives only the value of the new key.
+ `System.Collections.Generic.Queue<T>` and `Stack<T>`, whose `Elements` are in the order in which they are removed, with contracts on `Elements`: `InvalidOperationException`, thrown by `Dequeue`, `Pop` and `Peek` on an empty collection, is a precondition. `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>` and `OrderedDictionary<TKey, TValue>`, with the clauses of `Dictionary<TKey, TValue>`, and, for `OrderedDictionary<TKey, TValue>`, whose `Elements` are in the order of insertion, the position of the elements that its methods add. The concurrent collections of `System.Collections.Concurrent` have no such contracts: another thread can change them between two calls, so contracts that relate successive calls could prove what is false at run time.
+ `System.Collections.ObjectModel.Collection<T>`, as a derivable collection with the contracts of `List<T>` on `Elements`. They hold for a class of the compilation that derives from it, since it cannot override the protected methods `InsertItem`, `SetItem`, `RemoveItem` and `ClearItems`, and for `ObservableCollection<T>`, which derives from it, since the translated code cannot add a handler to its events.
+ `System.Version`, as a class whose comparison operators (`op_Equality`, `op_Inequality`, `op_LessThan`, `op_LessThanOrEqual`, `op_GreaterThan`, `op_GreaterThanOrEqual`) and the getters of `Major`, `Minor`, `Build` and `Revision` are framework functions that read no mutable state.
+ `System.Threading.CancellationToken`, as a readonly structure without fields, so that its default value exists, with `HasDefault`, whose members are methods.
+ `System.StringComparer`, with the getter of its static property `Ordinal`.
+ `System.StringComparison`, as a modeled enum, `newtype <<#name>> = int32` with the name that the translation library gives to an enum (see the Enums section of its specification), and the framework functions of `System.String` that take it, which read no mutable state: `StartsWith`, `EndsWith`, `Contains`, `IndexOf` and `LastIndexOf` with a `String` and a `StringComparison`, `Contains` and `IndexOf` with a `Char` and a `StringComparison`, `Replace` with two `String` and a `StringComparison`, and `Equals` with a `String` and a `StringComparison`, instance and static. A comparison that is not a member of the enum, for which .NET throws `ArgumentException`, is a precondition. Their results are specified for `Ordinal`, on the UTF-16 code units of the strings. For `OrdinalIgnoreCase`, an ordinal match is also a match, and for every comparison, two strings with the same code units are equal, and a string is not equal to `null`. The culture-sensitive comparisons are not specified otherwise, since Dafny cannot model case folding or culture rules. The overloads with a `Char`, `StartsWith`, `EndsWith`, `Contains` and `IndexOf`, and the overloads of `Replace` without a `StringComparison`, `Replace(String, String)` and `Replace(Char, Char)`, are ordinal, and are declared with the specification of `Ordinal`. The other overloads without a `StringComparison`, which are culture-sensitive, are not declared. `Replace` returns a new string, whose characters are given by a postcondition, as for `Concat`: an empty `oldValue`, for which .NET throws `ArgumentException`, is a precondition, a null `newValue` is the empty string, and a result too long for a string is an exit with an exception, as for `Concat`. The functions that return a position, `IndexOf` and `LastIndexOf`, have a body that gives the ordinal position for `Ordinal`, and an unspecified position, or -1, otherwise, rather than a postcondition, so that Dafny can evaluate the position on the characters of literals. An ordinal position that is not -1 is not before the start index, and the occurrence is entirely in the string: the position plus the length of the value is not greater than `Length`. This is not guaranteed for the other comparisons, for which the occurrence can have a length other than that of the value. `Contains` with a `Char` and a `StringComparison` has a body too, which gives the ordinal result for `Ordinal`, and otherwise a result that is only specified to be `true` for an ordinal match with `OrdinalIgnoreCase`. The ordinal predicates are defined recursively on the code units, rather than with slices or quantifiers, so that Dafny can evaluate them on the characters of literals.

The following types are needed by the ReaderWriter project of ContractCatalog, which reads and writes code contracts in a binary format:
+ `System.Collections.Immutable.ImmutableArray`, the static class, with its method `CreateBuilder<T>()`, and `System.Collections.Immutable.ImmutableArray<T>.Builder`, as a class that is a collection, with its methods `Add` and `ToImmutable`. `ToImmutable` ensures that the elements of its result, which is not the default value, are those of the builder.
+ `System.Text.Encoding`, with the getter of its static property `UTF8` and its method `GetBytes(System.String)`, and `System.Text.UTF8Encoding`, derived from `Encoding`, with its constructor `#ctor(System.Boolean,System.Boolean)` and its method `GetString(System.Byte[],System.Int32,System.Int32)`. Its contract documents `DecoderFallbackException`, which derives from `System.ArgumentException`: by the rule of the Throwing Methods section of the translation library specification, this exception is not represented, and the method cannot throw.
+ `System.IFormatProvider`, and `System.Globalization.CultureInfo`, which implements it, with the getter of its static property `InvariantCulture`.
+ The member `ToString(System.IFormatProvider)` of `System.Int32`, declared in the `int32` newtype as a framework function that reads no mutable state, so that it can be used in an interpolated string (see the Interpolated Strings section of the translation library specification).
+ `System.IO.InvalidDataException`, which is declared as an exception class.

The following type is needed by the DataModel.Models project of DataModel, whose records compute the hash code of their collections:
+ `System.HashCode`, listed in the manifest source and modeled in a Dafny file of the `System.Runtime` subdirectory, since the builder only generates the declarations of classes and interfaces. It is a datatype without fields, with the names that the translation library gives to a structure, although the .NET structure is not readonly: the translation library supports only calls of its static methods (see the Static Methods section of the translation library specification). The datatype declares the static method `Combine<T1, T2>(T1, T2)`, which returns `int32` and has no contract. It is a method, not a framework function: its result depends on the `GetHashCode` methods of its arguments, which can read mutable state. The other overloads of `Combine`, and the instance members `Add` and `ToHashCode`, are not declared: the builder lists them in `ExcludedMethods`, as the members of a modeled type that its model doesn't declare. On netstandard2.0, `System.HashCode` comes from the `Microsoft.Bcl.HashCode` package, with the same documentation comment ID, so that the same declaration applies.

The following members are needed by DataModelExtensions and AdptCore, whose scans reported them:
+ The enums `System.StringSplitOptions`, `System.Globalization.NumberStyles` and `System.Globalization.UnicodeCategory`, modeled as newtypes over `int32`.
+ Of `System.String`, the framework functions `LastIndexOf(System.Char)`, the last ordinal position of the character, `IndexOfAny(System.Char[])`, which reads the array, the first ordinal position of one of its characters, and the static `Join(System.Char,System.String[])`, which reads the array, the strings separated by the character, with a `null` string joined as an empty string, and the method `Split(System.Char,System.StringSplitOptions)`, whose result is a new array of the ordinal entries, trimmed of white space for `TrimEntries`, as `Trim` does, and without the empty entries for `RemoveEmptyEntries`. `ArgumentException`, for options that are not a combination of these two flags, is a precondition. The recursive functions of their definitions have the attribute `{:fuel 5}`, as do those of `Trim`, so that Dafny can evaluate them on short literals. `Join<T>(System.Char,System.Collections.Generic.IEnumerable{T})` is not declared, since values of type `IEnumerable<T>` are not supported.
+ Of `System.Char`, the static framework function `GetUnicodeCategory(System.Char)`, with a body that gives the category of an ASCII character, U+0000 to U+007F, as .NET does, and a member of the enum that is not specified for another code unit, since it depends on the Unicode tables of the runtime.
+ Of `System.Int32`, the static methods `TryParse(System.String,System.Globalization.NumberStyles,System.IFormatProvider,System.Int32@)` and `TryParse(System.ReadOnlySpan{System.Char},System.Globalization.NumberStyles,System.IFormatProvider,System.Int32@)`, whose out parameter is a return value. `ArgumentException`, for a style that is not valid for an integer, is a precondition: the valid styles are the combinations of the flags from `AllowLeadingWhite` to `AllowCurrencySymbol`, and `AllowHexSpecifier` or `AllowBinarySpecifier`, each alone or with `AllowLeadingWhite` and `AllowTrailingWhite`. The value is 0 when the result is `false`. The result is specified only for `NumberStyles.None`, which accepts only the ASCII digits, whatever the culture of the provider: the text is parsed when it has at least one digit, followed only by null characters, which .NET ignores, and its value is in the range of `int32`. The functions of the digits have the attribute `{:fuel 5}`, which lets Dafny evaluate numbers of two or three digits.
+ Of `System.Collections.Generic.List<T>`, the methods `FindIndex(System.Predicate{`0})`, whose result is -1 or an index of the list, and `TrueForAll(System.Predicate{`0})`, whose result is `true` for an empty list. `Invoke` of `Predicate<T>` is a method, so the elements that match cannot be stated. Both leave the list unchanged: the predicate is assumed not to change the list, which .NET doesn't detect, as `Sort(System.Comparison{`0})` assumes of its comparison.
+ Of `System.Collections.Immutable.ImmutableArray<T>`, the framework function `get_IsEmpty`, which reads no mutable state, with the precondition that the value is not the default value, and of `System.Collections.Generic.HashSet<T>`, the constructor `#ctor(System.Collections.Generic.IEqualityComparer{`0})`, whose parameter has the type `object?` (see the [Comparer Parameters](#comparer-parameters) section).
+ Of `System.MemoryExtensions`, the framework functions `AsSpan(System.String,System.Int32)` and `AsSpan(System.String,System.Int32,System.Int32)`, which read no mutable state, with the preconditions of `ArgumentOutOfRangeException` on the range, for which a `null` string has the length 0, and `StartsWith(System.ReadOnlySpan{System.Char},System.ReadOnlySpan{System.Char},System.StringComparison)`, which reads the objects of the spans, specified as `String.StartsWith(System.String,System.StringComparison)`.
+ `System.Span<T>`, as a modeled readonly structure that is a collection, with `HasDefault`, whose datatype has the default constructor, an empty span, and the constructor `WritableSpan(Array: array<T>, Start: int, Count: int)`, with `Valid()`, `Objects()`, the subset type `e_<<#hash>><T>`, `Elements`, `FromArray(a: array?<T>)` and the framework functions `get_Length`, `get_IsEmpty`, `get_Item(System.Int32)`, `Slice(System.Int32)` and `Slice(System.Int32,System.Int32)` and the method `ToArray`, as for `System.ReadOnlySpan<T>`, and the following, with fixed names (Spans): the framework function `AsReadOnly`, which reads no mutable state, whose result is the `ReadOnlySpan<T>` over the same array, or the default value for the default value, and the method `SetItem(index: int32, value: T)`, which requires `Valid()` and an index in the span, modifies `Objects()`, and ensures that the element of the array at `Start + index` is *value*, that the other elements of the array are unchanged, and that `Elements()` is the old elements with *value* at *index*. A member of another type whose signature uses `Span<T>`, such as `System.IO.Stream.Read(System.Span{System.Byte})`, is declared as any other member, since the type can be translated.
+ Of `System.MemoryExtensions`, the framework functions ``AsSpan``1(``0[])``, ``AsSpan``1(``0[],System.Int32)`` and ``AsSpan``1(``0[],System.Int32,System.Int32)``, which read no mutable state, whose result is a `Span<T>` over the array, the default value for a `null` array, with the preconditions of `ArgumentOutOfRangeException` on the range, for which a `null` array has the length 0.
+ Revealed by the scans of library 1.2.18: of `System.String`, the framework function `IndexOf(System.String,System.Int32,System.StringComparison)`, whose start index out of range is a precondition, specified for `Ordinal` as `IndexOf(System.String,System.StringComparison)` from the start index, the method `Split(System.Char[])`, whose result is a new array of the ordinal pieces between the separators, or between white space for a `null` or empty array, and the constructor `#ctor(System.Char,System.Int32)`, listed in the manifest source as a framework function, declared as a static function of the trait whose result has the character repeated, with the precondition of `ArgumentOutOfRangeException` on a negative count; of `System.Int32`, the framework function `CompareTo(System.Int32)`, of which only the sign of the result is specified, as .NET documents it; of `ImmutableArray<T>`, the framework functions `AddRange(System.Collections.Immutable.ImmutableArray{`0})` and `RemoveAt(System.Int32)`, which read no mutable state, with the precondition that the arrays are not the default value, and, for `RemoveAt`, that the index is in the array.
+ Revealed by the scans of library 1.2.20: `System.Array`, as a modeled type that declares only the static method `TrueForAll``1(``0[],System.Predicate{``0})`, which returns `true` for an empty array, and assumes, as `List<T>.TrueForAll`, that the predicate doesn't change the array, and, of `System.String`, the static framework function `CompareOrdinal(System.String,System.String)`, of which only the sign of the result is specified: it compares the code units in order with the recursive predicate `OrdinalLess`, with the attribute `{:fuel 5}`, and a `null` string is less than any other string. `ToFrozenDictionary` is not declared, since its source is an `IEnumerable<T>`.
+ For the lambdas of AdptCore (library 1.2.26): of `ImmutableArray<T>`, the framework function `Contains(`0)`, which reads no mutable state, with the precondition that the value is not the default value, of which only the result for an empty array is specified, since `EqualityComparer<T>.Default` is not known to Dafny, and, of `FrozenSet<T>` and `FrozenDictionary<TKey, TValue>`, the framework functions `Contains(`0)` and `ContainsKey(`0)` declared without `reads` clause, since a frozen collection never changes, with the clause `decreases {} as set<object>`, which stays below the measure of the function they override in the interface of the collection, which reads it. For the same reason, both are listed in the manifest source with `ElementsReadsNoState`, their models redeclare `Elements` without `reads` clause and with the same `decreases` clause, and their static property `Empty` is a framework function that reads no mutable state, whose result has no element, so that a property initialized with it, as `ConditionTable` in AdptCore, has no call.
+ For the contracts of the catalog on durations: of `System.TimeSpan`, the static readonly fields `Zero` and `MaxValue`, the second one for the loops that end at a limit (Loops With a Time Limit), and the framework function `get_TotalMilliseconds`, whose result is, as .NET computes it, the number of ticks converted to `double` and divided by 10000, limited to the range from -922337203685477 to 922337203685477, and, of `System.Threading.Timeout`, a modeled static class, the static readonly field `InfiniteTimeSpan`, a duration of -1 millisecond. The three fields are listed in `Functions` with their documentation comment IDs, which begin with `F:`, and declared in the models as static functions without parameters that read no mutable state, with the name of the field. The other fields of the declared types stay undeclared.
+ `System.Diagnostics.Stopwatch` and `System.Threading.Thread`, as classes without model. Their contracts, and those of `System.Threading.Tasks.Task.Delay`, are written by hand in the contract catalog, with the source `Manual`:
  * `Stopwatch.Elapsed`: the postcondition `result >= System.TimeSpan.Zero`.
  * `Thread.Sleep(int)` and `Task.Delay(int)`, with or without a cancellation token: the precondition that the number of milliseconds is at least -1, the value of `Timeout.Infinite`.
  * `Thread.Sleep(TimeSpan)`: the precondition `timeout.TotalMilliseconds >= -1 && timeout.TotalMilliseconds <= int.MaxValue`.
  * `Task.Delay(TimeSpan)`, with or without a cancellation token: the same precondition with the bound 4294967294, which .NET accepts.

## Future Features

The invariants of the contract catalog are not translated.
