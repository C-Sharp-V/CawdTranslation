# Contract Analysis With Dafny - Exact Rationals And Integers - Proposal

This document proposes how the translation library and the CAWD framework could support the exact rational and integer types of [MpfrDotNet](https://github.com/dlebansais/MpfrDotNet), `mpq_t` and `mpz_t`, by translating them to Dafny's `real` and `int`. It is not part of the specification: once accepted, its content is meant to be written into the [translation library specification](../CAWD-TranslationLibrary-Specifications.md) and the [framework specification](../CAWD-Framework-Specifications.md).

Status: proposal, 2026-11-24, revised 2026-11-26. The analysis is based on MpfrDotNet 1.1.1, the `dlebansais.MpfrDotNet` package on nuget.org, and on the support of `float` and `double` in version 1.4.0 of the translation library.

## Summary

MpfrDotNet binds the MPIR library on Windows and the GMP library on Linux. Their `mpq_t` type is an exact rational number of unlimited size, and their `mpz_t` type is an integer of unlimited size. Their arithmetic is exact: addition, subtraction, multiplication, division by a nonzero value and comparisons give the mathematical result, without rounding and without overflow. This is exactly what Dafny's `real` and `int` represent.

The proposal translates `mpq_t` to `real` and `mpz_t` to `int`, for the subset of their API that behaves as a value: the operators, which create a new instance, and the members that read a value without changing it. Members that modify an instance, or depend on its identity, are not supported.

Unlike `float` and `double`, no rounding has to be modeled, except in the conversions to and from these types: Dafny reasons on the exact values the code computes, so the verification is both sound and as complete as Dafny's arithmetic. The cost is in the integration of a type from an assembly that is not part of .NET, and in the rules that keep a reference type within a value model.

`mpf_t` and `mpfr_t` are out of scope: they are floating-point types with a chosen precision, whose results are rounded. They could later follow the rounding model of `float` and `double`, with the precision as a parameter.

## Background

This section is informative.

### Why Exact Rationals

Dafny's `real` is the type of exact rational numbers in practice: Dafny has no operation, such as a square root, that would leave the rationals, and Z3 decides linear arithmetic over them. Code written with `mpq_t` computes with the same values. So a C# program that uses `mpq_t` for money, rates or ratios can be verified with exact postconditions, such as a total that a transfer leaves unchanged, or a bound on the error of an explicit rounding, which neither `double` nor fixed-point integers allow.

Dafny's `int` is an unbounded integer, which `mpz_t` is too: an operation on `mpz_t` never overflows, and no overflow check is needed.

### What MpfrDotNet Guarantees

The rational functions of MPIR and GMP assume canonical operands: a positive denominator, and no common factor between the numerator and the denominator. The comparison and equality functions give wrong answers for operands that are not canonical. Since version 1.1.1, MpfrDotNet canonicalizes every value it builds: the constructors from a numerator and a denominator, and from a string, always return a canonical value. Their overloads with a `canonicalize` parameter ignore it, and are marked `[Obsolete]`, so their use is a warning, and an error in a project that treats warnings as errors.

MPIR and GMP don't report a division by zero with an error code: they raise a signal that ends the process. MpfrDotNet 1.1.1 checks the divisors and the denominators before the native call, and throws `DivideByZeroException`. The model makes a division by zero a verification error, as for the division of integers.

MpfrDotNet 1.1.1 also checks the other arguments that would end the process, throws `ObjectDisposedException` when an instance is used after it is disposed, and releases the native memory in the finalizers.

## Value Model

### Principle

An `mpq_t` or `mpz_t` instance is a reference to a native value. In the supported subset of the API, an instance is created with its value and never modified: every operator returns a new instance. Within this subset, two references to the same instance are indistinguishable from two instances with the same value, so the instance can be modeled by its value.

The translation enforces the subset: a use of a member that modifies an instance, or that depends on its identity, is not supported. The list is in [Unsupported Members](#unsupported-members).

### Types

| C# type | Dafny type |
|---------|------------|
| `MpirDotNet.mpq_t`, not annotated as nullable | `rational`, declared as `newtype rational = real` |
| `MpirDotNet.mpz_t`, not annotated as nullable | `integer`, declared as `newtype integer = int` |
| `mpq_t?`, or `mpq_t` in a nullable-disabled context | `Nullable<rational>` |
| `mpz_t?`, or `mpz_t` in a nullable-disabled context | `Nullable<integer>` |

The types are declared in the `MpfrDotNet` assembly, in the `MpirDotNet` namespace. `rational` and `integer` are newtypes without constraint, with fixed names, as `int32` is for `int`: they have the values and the operators of `real` and `int`, and the framework declares the members of `mpq_t` and `mpz_t` in them (see [Framework Integration](#framework-integration)). In the tables below, `real` and `int` stand for them, and a conversion between them is written with `as`. The `Nullable` datatype is the one that represents nullable value types (see the Nullable Value Types section of the specification). A member access, an arithmetic operator or a conversion on a value that can be `null` requires Dafny to prove that it is not `null`, as for any dereference: in C#, these members pass the reference to native code, which throws `NullReferenceException`. The comparisons and the equality accept `null` (see [Operators](#operators)).

A type argument `mpq_t` or `mpz_t`, as in `List<mpq_t>`, is translated to `real` or `int`, so that a collection of these values is a collection of values.

### Disposal

`mpq_t` and `mpz_t` implement `IDisposable`, and release their native memory in `Dispose`. In the model, `Dispose` has no effect, and a `using` declaration or statement on these types is translated as if it had no resource: the value remains available.

This is a trusted assumption: the code must not use an instance after disposing of it, which the translation doesn't check. MpfrDotNet throws `ObjectDisposedException` in this case, and IDisposableAnalyzers reports most uses after disposal. A future version can make a use after disposal a verification error, by tracking a disposal flag for each variable.

The following is informative. Since MpfrDotNet 1.1.1, the finalizers release the native memory, so the temporaries that an expression such as `a + b * c` creates, which the code never disposes, don't leak. Code written in the value style of this proposal relies on them.

## Operations On `mpq_t`

### Operators

| C# | Dafny | Notes |
|----|-------|-------|
| `x + y`, `x - y`, `x * y` | `x + y`, `x - y`, `x * y` | Exact. |
| `x / y` | `x / y` | Dafny reports an error if it cannot prove `y != 0.0`, where MpfrDotNet throws `DivideByZeroException`. |
| `-x` | `-x` | |
| `x < y`, `x <= y`, `x > y`, `x >= y` | The same operators | Also with a right operand of type `mpz_t`, and with an operand of type `long` or `ulong` on either side, converted to `real`. An `int` or `uint` operand is converted to `long` or `ulong` by C#. |
| `x == y`, `x != y` | The same operators | Value equality, which `mpq_t` overloads, with the same operand types. |
| The comparisons and the equality with a `double` or `float` operand, on either side | See below | |
| `x << n`, `x >> n` | Not supported in this version | They multiply or divide by 2<sup>n</sup>, or the opposite for a negative *n*. They can be added with the `Pow2` function of the floating-point model. |

The compound assignments `+=`, `-=`, `*=` and `/=` assign a new instance to the variable, and are supported with the same rules.

MpfrDotNet orders `null` before any value: `null < x` is true for any `x` that is not `null`, `null <= null` and `null == null` are true, and `null < null` is false. A comparison with an operand that can be `null` is translated with this order, unlike the lifted comparisons of nullable value types, which are false when an operand is `null`. An operand of type `long`, `ulong` or `double` is never `null`.

A comparison with a `double` operand *d* compares with its exact value: it is false if *d* is NaN, except `!=`, which is true; it compares as if *d* were greater than any value if *d* is positive infinity, and smaller if *d* is negative infinity; and it compares with `<<d>>.v` otherwise. A `float` operand is converted to `double` by C#, exactly.

### Members

| Member | Translation |
|--------|-------------|
| `Sign` | `-1`, `0` or `1`, according to the sign of the value. |
| `Abs()` | The absolute value. |
| `Inverse()` | `1.0 / x`. Dafny reports an error if it cannot prove `x != 0.0`. |
| `Equals(mpq_t? other)`, `IsEqualTo(mpq_t other)` | Value equality, `false` for `null`. |
| `CompareTo(mpq_t? other)`, `CompareTo(mpz_t? other)`, `CompareTo(long other)`, `CompareTo(ulong other)` | An integer whose sign is the sign of `x - other`: MPIR and GMP don't guarantee that it is -1, 0 or 1. Positive for `null`, as for the other comparable types of .NET. |
| `CompareTo(double other)` | As above, with the order of the comparisons with a `double`: positive for NaN. |
| `GetNumerator()`, `GetDenominator()` | The numerator and the denominator of the canonical form, as `mpz_t`. Each call returns a new instance in MpfrDotNet 1.1.1, so they behave as values. See below. |

All these members are framework functions that read no mutable state, and can be used in conditions.

`GetNumerator` and `GetDenominator` are declared as framework functions `Numerator(x: real): int` and `Denominator(x: real): int`, whose postconditions state `Denominator(x) > 0` and `Numerator(x) as real / Denominator(x) as real == x`, and, for an integer value, `x == x.Floor as real`, that `Denominator(x) == 1` and `Numerator(x) == x.Floor`. The postconditions don't state that the fraction is canonical in general, which Dafny cannot use without nonlinear reasoning, but only this consequence of it. It is sound because every value of MpfrDotNet 1.1.1 is canonical, and the canonical fraction of an integer has the denominator 1. It lets Dafny prove that the floor of an integer value is that value, such as the floor of an amount in whole cents multiplied by 100. With them, the floor of `x` is written `x.GetNumerator().Quotient(x.GetDenominator(), Rounding.TowardNegativeInfinity)`, which Dafny can reason on, since the divisor is positive (see [Operations On `mpz_t`](#operations-on-mpz_t)), and the ceiling and the truncation likewise, with the other rounding modes once they are supported.

The following is informative. MpfrDotNet has no `Floor()`, `Ceiling()` or `Truncate()` on `mpq_t`, following GMP, whose rational API is deliberately small: it gives access to the numerator and the denominator, and leaves rounding to the integer division functions. This proposal doesn't ask for them.

### Construction

| C# | Translation |
|----|-------------|
| `new mpq_t()` | `0.0` |
| `new mpq_t(mpq_t other)` | The value of `other`. |
| `new mpq_t(mpz_t source)` | `source as real` |
| `new mpq_t(long op)`, `new mpq_t(ulong op)` | `op as real` |
| `new mpq_t(long numerator, ulong denominator)`, and the overload with an `ulong` numerator | `numerator as real / denominator as real`. Dafny reports an error if it cannot prove `denominator != 0`. |
| `new mpq_t(mpz_t numerator, mpz_t denominator)` | `numerator as real / denominator as real`, with the same rule. |
| The overloads of the three constructors above with a `canonicalize` parameter | The same translation: the parameter is ignored. These overloads are obsolete, and C# reports their use. |
| `new mpq_t(double op)`, and the implicit conversions from `double` and `float` | The exact value of `op`: `<<op>>.v`. Dafny reports an error if it cannot prove that `op` is finite, where MpfrDotNet throws `OverflowException`. A constant `op` is translated to its exact value directly. |
| `new mpq_t(string text)`, `new mpq_t(string text, int strBase)` | Supported only with a constant string, and a constant base, parsed by the translation library with the rules of `mpq_set_str`, and canonicalized. A string that is not valid, or a zero denominator, is not supported. Other arguments are not supported. |
| The implicit conversions from `int`, `uint`, `long` and `ulong` | The integer as `real`. Since MpfrDotNet 1.1.1, these conversions are exact: C# no longer converts the integer to `double` first. |
| `new mpq_t(mpf_t source)` | Not supported, with the other members of `mpf_t`. |

Since every value MpfrDotNet builds is canonical, the translation doesn't need to check the canonical form of constant fractions.

The implicit conversion from `double` is exact, but the `double` is not the decimal number written in the code: `mpq_t rate = 0.03;` is 0.0299999999999999988897769753748…. The translation gives this exact value, so a postcondition that expects 3/100 fails, which is the right outcome.

### Conversions To Other Types

| Conversion | Translation |
|------------|-------------|
| The explicit conversion to `double` | `Round64(x)`: MpfrDotNet 1.1.1 rounds to the nearest `double`, which is the rounding of the floating-point model. |
| The explicit conversion to `float` | `Round32(x)`: MpfrDotNet rounds once, directly to the nearest `float`. |

The members of `IConvertible` are not supported.

## Operations On `mpz_t`

| C# | Translation |
|----|-------------|
| `+`, `-`, `*`, unary `-`, `++`, `--`, and their mixed forms with `long` and `ulong` | Exact operations on `int`. |
| The comparisons and the equality, including their mixed forms with integer types | The same operators on `int`, with the order of `null` of `mpq_t`. |
| The comparisons and the equality with a `float` or `double` operand | As for `mpq_t`. |
| `/` and `%`, and their mixed forms | Not supported. They truncate the quotient toward zero, while Dafny uses the Euclidean division, as for the signed integer types of C#. |
| `Quotient(y, Rounding.TowardNegativeInfinity)` and `Remainder(y, Rounding.TowardNegativeInfinity)`, with an `mpz_t` or `ulong` divisor | `x / y` and `x % y`. Dafny reports an error if it cannot prove `y > 0`: for a positive divisor, the Euclidean division of Dafny and the floor division agree. Other rounding modes are not supported, including the default one, `Rounding.TowardZero`, so the rounding argument must be written. |
| `Abs()`, `Sign` | The absolute value, and the sign. |
| `Equals`, `CompareTo` | As for `mpq_t`. |
| `new mpz_t()`, `new mpz_t(mpz_t other)`, the constructors and the implicit conversions from integer types | The value. |
| `Zero`, `One`, `Two`, `Three`, `Ten`, `NegativeOne`, `NegativeTwo`, `NegativeThree`, `NegativeTen` | The value. Each access returns a new instance. |
| `new mpz_t(double op)`, and the implicit conversions from `double` and `float` | `FloatTruncate(<<op>>)`, the value truncated toward zero. Dafny reports an error if it cannot prove that `op` is finite, where MpfrDotNet throws `OverflowException`. |
| `new mpz_t(string text, ...)` | A constant string, parsed by the translation library. Other arguments are not supported. |
| `new mpz_t(BigInteger value)`, and the implicit conversion from `BigInteger` | `BigIntegerIntegerOf(<<value>>)`, the integer of the model of `BigInteger` (see the framework specification). Exact. |
| The explicit conversion to `BigInteger` | `BigIntegerOf(<<x>>)`. Exact. |
| The constructors from a `bitcount_t` or a byte array | Not supported. |
| The explicit conversions to integer types | The value, as the target type. Dafny reports an error if it cannot prove that the value is in the range of the type, where MpfrDotNet 1.1.1 throws `OverflowException`. |
| The explicit conversions to `double` and `float` | `IntegerToFloat64(x)` and `IntegerToFloat32(x)`, as for the conversions of the integer types of C#: MpfrDotNet 1.1.1 rounds to nearest, and overflows to an infinity. |

## Unsupported Members

The following members modify an instance, depend on its identity, or have no exact model, and are not supported:
+ `mpq_t.SetNumerator`, `SetDenominator`, `Canonicalize`, `Swap`, and `Clone`, which returns `object`.
+ The static classes `mpq`, `mpz`, `mpf` and `mpfr`, whose functions write their result into an argument.
+ `CreateArray` and `ClearArray`.
+ `mpz_t.Divide`, `NthRoot` and `SqrtRemainder` with `out` results, and the other members of `mpz_t` not listed above: the bitwise members, the number-theoretic members such as `PowerMod`, `IsDivisible`, `Pow`, `NthRoot` and `Sqrt`, and the random number generators. Some of them can be added later, as framework functions with an exact model.
+ `ToString`, `ToByteArray`, and the parsing of a non-constant string.
+ `Equals(object? obj)`, `CompareTo(object? obj)` and `GetHashCode`: use `Equals(mpq_t? other)`, `IsEqualTo` or `==`, and `CompareTo` with an argument of a supported type.
+ `object.ReferenceEquals` on these types, a conversion to `object` or to an interface, and the use of an instance in a `lock` statement.

## Framework Integration

The framework declares the types of .NET, from the assemblies of the reference pack. `mpq_t` and `mpz_t` come from another assembly, and are declared as modeled types, as `System.Double` or `System.Numerics.BigInteger` are:
+ The manifest source lists them as modeled types, and their supported members as framework functions that read no mutable state.
+ A Dafny model of the framework, in a `MpfrDotNet` subdirectory, declares the newtypes `rational` and `integer`, and in them the supported members, with the names that the translation library gives to the members of `mpq_t` and `mpz_t`, as the model of `int32` does for `int`: the operators, the conversions, the constructors, as static functions, and the other members, with bodies written with the operators of `real` and `int`, so that Dafny reasons on the exact values. The members that the model doesn't declare are excluded, as for any modeled type, and the translation library reports their use as not supported.
+ The framework builder loads the `MpfrDotNet` assembly of the `dlebansais.MpfrDotNet` package, at a version fixed in its project, with the reference assemblies, so that it can resolve the documentation comment IDs of the types and their members.
+ The manifest source and the framework manifest list the external assemblies, those that are not in the reference pack: for each one, its name, `MpfrDotNet`, and the versions of the assembly that the declarations are valid for, a strict list, starting with 1.1.1.18, the version of the assembly of MpfrDotNet 1.1.1. The builder checks that the assembly it loads is listed with its version. The translation library recognizes these types by their documentation comment ID, and a compilation that references a version of the assembly that is not listed is not supported, since its members could behave differently. This excludes version 1.1.0, whose constructors don't canonicalize by default and whose finalizers leak.

Since the members are framework functions, a call of a member, an operator or a conversion of these types is translated as a call of the framework function, as for the other modeled types. The translation library translates the types themselves, the `Dispose` calls and the `using` statements, and the constant strings.

## Platform

MpfrDotNet 1.1.1 supports Windows and Linux, on x64 only. On Windows, its package contains the native MPIR and MPFR libraries. On Linux, it requires .NET 10 and the GMP and MPFR libraries installed separately, and its integer and rational types use GMP instead of MPIR. The integer and rational functions of MPIR and GMP give the same results, so the model is the same on both platforms.

The verification doesn't run the code, and the `netstandard2.0` assembly of the package is enough to build and translate a project on any platform.

## Changes To MpfrDotNet

Version 1.1.1 made the following changes, which this proposal needed or recommended: the finalizers release the native memory, every value is canonical, the conversions from `long` and `ulong` are exact, the divisions by zero and the uses after disposal throw exceptions instead of ending the process, and the conversion to `double` rounds to nearest.

One change remains recommended, and is not required by the translation: make the conversion from `double` to `mpq_t` explicit, since it silently gives the exact binary value: `mpq_t rate = 0.03;` is 0.0299999999999999988897769753748….

## Work To Do

### Framework

1. Load the `MpfrDotNet` assembly in the builder, list the external assemblies and their versions in the manifest source and the framework manifest, and list `mpq_t` and `mpz_t` as modeled types.
2. Declare `rational` and `integer` and the supported members in a Dafny model, including `GetNumerator` and `GetDenominator` with their postconditions, and the conversions from and to `BigInteger`.

### Translation Library

3. Translate `mpq_t` and `mpz_t`, and their nullable forms, to `rational`, `integer` and `Nullable`, and check the version of the `MpfrDotNet` assembly.
4. Translate the operators, the compound assignments, the supported members, the constructors and the conversions, including those from and to `double`, `float` and `BigInteger`, as calls of the framework functions.
5. Parse the constant strings.
6. Translate `Dispose` and the `using` declarations and statements on these types as having no effect.
7. Report the unsupported members with a new unsupported feature code, for example `UnsupportedRationalMember`, whose message names the member and suggests an alternative where there is one, such as `Quotient` with an explicit rounding instead of `/` on `mpz_t`.

### Specification

8. Specify the external value types in the framework specification, and the translation in a new section of the translation library specification, with the new unsupported feature code and its documentation page.

### Tests

9. Unit tests of the translation of each construct.
10. Verification tests: exact postconditions that must verify, such as `(a + b) - b == a`, the floor computed with `Quotient`, and errors that must be reported, such as a division by a value that can be zero, a conversion of a `double` that can be NaN, or a conversion to `long` out of range.
11. Differential tests against MpfrDotNet 1.1.1: the parsing of constant strings, the order of `null` and of the mixed comparisons with `double`, the sign of `CompareTo`, the floor division with a positive divisor, and the conversions from and to `double`.

## Open Questions

+ Use after disposal: is the trusted assumption acceptable for a first version, or should a use after `Dispose` be a verification error from the start?
+ Is the external assembly mechanism worth generalizing, for other libraries whose types behave as values?
