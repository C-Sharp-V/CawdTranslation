# Contract Analysis With Dafny - Exact Rationals And Integers - Proposal

This document proposes how the translation library and the CAWD framework could support the exact rational and integer types of [MpfrDotNet](https://github.com/dlebansais/MpfrDotNet), `mpq_t` and `mpz_t`, by translating them to Dafny's `real` and `int`. It is not part of the specification: once accepted, its content is meant to be written into the [translation library specification](../CAWD-TranslationLibrary-Specifications.md) and the [framework specification](../CAWD-Framework-Specifications.md).

Status: proposal, 2026-11-24. The analysis is based on MpfrDotNet 1.1.0.

## Summary

MpfrDotNet binds the MPIR library, whose `mpq_t` type is an exact rational number of unlimited size, and whose `mpz_t` type is an integer of unlimited size. Their arithmetic is exact: addition, subtraction, multiplication, division by a nonzero value and comparisons give the mathematical result, without rounding and without overflow. This is exactly what Dafny's `real` and `int` represent.

The proposal translates `mpq_t` to `real` and `mpz_t` to `int`, for the subset of their API that behaves as a value: the operators, which create a new instance, and the members that read a value without changing it. Members that modify an instance, or depend on its identity, are not supported.

Unlike the [floating-point proposal](CAWD-FloatingPoint-Proposal.md), no rounding has to be modeled: Dafny reasons on the exact values the code computes, so the verification is both sound and as complete as Dafny's arithmetic. The cost is in the integration of a type from an assembly that is not part of .NET, and in the rules that keep a reference type within a value model.

`mpf_t` and `mpfr_t` are out of scope: they are floating-point types with a chosen precision, whose results are rounded. They could later follow the rounding model of the floating-point proposal, with the precision as a parameter.

## Background

This section is informative.

### Why Exact Rationals

Dafny's `real` is the type of exact rational numbers in practice: Dafny has no operation, such as a square root, that would leave the rationals, and Z3 decides linear arithmetic over them. Code written with `mpq_t` computes with the same values. So a C# program that uses `mpq_t` for money, rates or ratios can be verified with exact postconditions, such as a total that a transfer leaves unchanged, or a bound on the error of an explicit rounding, which neither `double` nor fixed-point integers allow.

Dafny's `int` is an unbounded integer, which `mpz_t` is too: an operation on `mpz_t` never overflows, and no overflow check is needed.

### What MPIR Assumes

MPIR's rational functions assume canonical operands: a positive denominator, and no common factor between the numerator and the denominator. The functions that compute a result, such as `mpq_add`, give a canonical result from canonical operands, but the functions that build a value from its parts don't canonicalize it unless asked, and the comparison and equality functions give wrong answers for operands that are not canonical. For example, `new mpq_t(2, 4)` in MpfrDotNet, whose `canonicalize` parameter is `false` by default, is a value for which `==` with `new mpq_t(1, 2, canonicalize: true)` is false. The model requires every `mpq_t` value to be canonical (see [Construction](#construction)).

MPIR doesn't report a division by zero with an error code: it raises a signal that typically aborts the process. The model makes it a verification error, as for the division of integers.

## Value Model

### Principle

An `mpq_t` or `mpz_t` instance is a reference to a native value. In the supported subset of the API, an instance is created with its value and never modified: every operator returns a new instance. Within this subset, two references to the same instance are indistinguishable from two instances with the same value, so the instance can be modeled by its value.

The translation enforces the subset: a use of a member that modifies an instance, or that depends on its identity, is not supported. The list is in [Unsupported Members](#unsupported-members).

### Types

| C# type | Dafny type |
|---------|------------|
| `MpirDotNet.mpq_t`, not annotated as nullable | `real` |
| `MpirDotNet.mpz_t`, not annotated as nullable | `int` |
| `mpq_t?`, or `mpq_t` in a nullable-disabled context | `Nullable<real>` |
| `mpz_t?`, or `mpz_t` in a nullable-disabled context | `Nullable<int>` |

The `Nullable` datatype is the one that represents nullable value types (see the Nullable Value Types section of the specification). A member access or an operator on a value that can be `null` requires Dafny to prove that it is not `null`, as for any dereference: in C#, the operators of MpfrDotNet pass the reference to native code, which doesn't check it.

A type argument `mpq_t` or `mpz_t`, as in `List<mpq_t>`, is translated to `real` or `int`, so that a collection of these values is a collection of values.

### Disposal

`mpq_t` and `mpz_t` implement `IDisposable`, and release their native memory in `Dispose`. In the model, `Dispose` has no effect, and a `using` declaration or statement on these types is translated as if it had no resource: the value remains available.

This is a trusted assumption: the code must not use an instance after disposing of it, which the translation doesn't check. IDisposableAnalyzers reports most uses after disposal. A future version can make a use after disposal a verification error, by tracking a disposal flag for each variable.

The following is informative. In MpfrDotNet 1.1.0, the finalizers of `mpq_t` and `mpz_t` don't release the native memory: `Dispose(false)` skips `DisposeNow()`. Every temporary created by an operator in an expression such as `a + b * c`, which is never disposed explicitly, leaks its native memory. Code written in the value style of this proposal relies on temporaries, so this must be fixed in MpfrDotNet before the support is released. The fix is separate from this proposal.

## Operations On `mpq_t`

### Operators

| C# | Dafny | Notes |
|----|-------|-------|
| `x + y`, `x - y`, `x * y` | `x + y`, `x - y`, `x * y` | Exact. |
| `x / y` | `x / y` | Dafny reports an error if it cannot prove `y != 0.0`. |
| `-x` | `-x` | |
| `x < y`, `x <= y`, `x > y`, `x >= y` | The same operators | Also with an `mpz_t` operand, converted to `real`. |
| `x == y`, `x != y` | The same operators | Value equality, which `mpq_t` overloads. Also with an `mpz_t` operand. |
| `x << n`, `x >> n` | Not supported in this version | They multiply or divide by 2<sup>n</sup>. They can be added as framework functions. |

The compound assignments `+=`, `-=`, `*=` and `/=` assign a new instance to the variable, and are supported with the same rules.

### Members

| Member | Translation |
|--------|-------------|
| `Sign` | `-1`, `0` or `1`, according to the sign of the value. |
| `Abs()` | The absolute value. |
| `Inverse()` | `1.0 / x`. Dafny reports an error if it cannot prove `x != 0.0`. |
| `Equals(mpq_t? other)`, `Equals(object? obj)` with an `mpq_t` argument | Value equality, `false` for `null`. |
| `CompareTo(mpq_t? other)` | An integer whose sign is the sign of `x - other`: MPIR doesn't guarantee that it is -1, 0 or 1. Positive for `null`, as for the other comparable types of .NET. |
| `Floor()`, `Ceiling()`, `Truncate()` | `x.Floor` as an `mpz_t`, and the equivalent for the other two. These members don't exist in MpfrDotNet 1.1.0 (see [Changes To MpfrDotNet](#changes-to-mpfrdotnet)). |

All these members are framework functions that read no mutable state, and can be used in conditions.

### Construction

| C# | Translation |
|----|-------------|
| `new mpq_t()` | `0.0` |
| `new mpq_t(mpq_t other)` | The value of `other`. |
| `new mpq_t(mpz_t source)` | `source as real` |
| `new mpq_t(long numerator, ulong denominator, bool canonicalize)`, and the overload with an `ulong` numerator | `numerator as real / denominator as real`. Dafny reports an error if it cannot prove `denominator != 0`. See below for `canonicalize`. |
| `new mpq_t(mpz_t numerator, mpz_t denominator, bool canonicalize)` | `numerator as real / denominator as real`, with the same rules. |
| `new mpq_t(double op)` and the implicit conversion from `double` | Supported only with a constant argument, translated to the exact value of the `double`, as the floating-point proposal translates literals. Other arguments are not supported until `double` is. |
| `new mpq_t(string text, ...)` | Supported only with a constant string, parsed by the translation library with the rules of `mpq_set_str`, in base 10 unless the base is a constant. Other arguments are not supported. |
| The implicit conversion from `int`, `short`, `byte` and their unsigned variants | The integer as `real`. C# applies the implicit conversion from `double` after converting the integer to `double`, which is exact for these types. |
| The implicit conversion from `long` and `ulong` | Not supported. C# converts the value to `double` first, which rounds it above 2<sup>53</sup>, silently. The code uses `new mpq_t(value, 1UL, canonicalize: true)` instead. |

A value built from a numerator and a denominator must be canonical (see [What MPIR Assumes](#what-mpir-assumes)). The construction is supported if one of the following holds:
+ The `canonicalize` argument is the constant `true`.
+ The numerator and the denominator are constants, and the translation library checks that the denominator is positive and that they have no common factor.

Otherwise, it is not supported, with a message that suggests passing `canonicalize: true`.

The parsing of a constant string follows the same rule: a string that doesn't give a canonical fraction requires `canonicalize: true`.

### Conversions To Other Types

The explicit conversions to `double` and `float` are not supported until `double` is. With the floating-point proposal, the conversion to `double` is `Round64(x)`, since `mpq_get_d` truncates instead of rounding to nearest, so the property list of `Round64` would need a truncating variant. This is left to the floating-point specification.

The members of `IConvertible` are not supported.

## Operations On `mpz_t`

| C# | Translation |
|----|-------------|
| `+`, `-`, `*`, unary `-`, `++`, `--`, and their mixed forms with `long` and `ulong` | Exact operations on `int`. |
| The comparisons and equality, including their mixed forms with integer types | The same operators on `int`. The mixed forms with `float` and `double` are not supported. |
| `/` and `%` | Not supported. MPIR truncates the quotient toward zero, while Dafny uses the Euclidean division, as for the signed integer types of C#. |
| `Quotient(y, Rounding.TowardNegativeInfinity)` and `Remainder(y, Rounding.TowardNegativeInfinity)`, with an `mpz_t` or `ulong` divisor | `x / y` and `x % y`. Dafny reports an error if it cannot prove `y > 0`: for a positive divisor, the Euclidean division of Dafny and the floor division of MPIR agree. Other rounding modes are not supported. |
| `Abs()`, `Sign` | The absolute value, and the sign. |
| `Equals`, `CompareTo` | As for `mpq_t`. |
| `new mpz_t()`, `new mpz_t(mpz_t other)`, the constructors and the implicit conversions from integer types | The value. |
| `new mpz_t(string text, ...)` | A constant string, parsed by the translation library. Other arguments are not supported. |
| The constructors and implicit conversions from `float`, `double` and `BigInteger`, the constructors from a `bitcount_t` or a byte array | Not supported. |
| The explicit conversions to integer types | The value, as the target type. Dafny reports an error if it cannot prove that the value is in the range of the type: MPIR returns the low-order bits of a value out of range, silently. |

## Unsupported Members

The following members modify an instance, depend on its identity, or have no exact model, and are not supported:
+ `mpq_t.SetNumerator`, `SetDenominator`, `Canonicalize`, `Swap`, `GetNumerator`, `GetDenominator`, and `Clone`.
+ The static classes `mpq`, `mpz`, `mpf` and `mpfr`, whose functions write their result into an argument.
+ `CreateArray` and `ClearArray`.
+ The bitwise members of `mpz_t`, the number-theoretic members such as `PowerMod`, `NthRoot` and `Sqrt`, and the random number generators. Some of them can be added later, as framework functions with an exact model.
+ `ToString` and the parsing of a non-constant string.
+ `object.ReferenceEquals` on these types, a conversion to `object` or to an interface, and the use of an instance in a `lock` statement.

## Framework Integration

The framework declares the types of .NET, from the assemblies of the reference pack. `mpq_t` and `mpz_t` come from another assembly, which needs a new kind of declaration:
+ The framework manifest lists the external value types: for each one, its documentation comment ID (`T:MpirDotNet.mpq_t`, `T:MpirDotNet.mpz_t`), the name of its assembly (`MpfrDotNet`), the versions of the assembly the declarations are valid for, and its Dafny type.
+ The members are declared by hand in a Dafny module of the framework, not generated from the contract catalog: their translation is fixed by this proposal, not derived from their documentation.
+ The translation library recognizes these types by their documentation comment ID and their assembly. A compilation that references a version of MpfrDotNet outside the listed versions is not supported, since its members could behave differently.

The translation of the supported members is direct, as listed above, and needs no framework function except for `Sign`, `Floor`, `Ceiling`, `Truncate`, `CompareTo`, and the parsing of constants, which the translation library does itself.

## Platform

The native libraries of MpfrDotNet are built for Windows, and its assembly targets `net10.0-windows7.0` among others. The verification doesn't run the code, and the `netstandard2.0` assembly is enough to build and translate a project on any platform, but the verified code only runs on Windows.

## Changes To MpfrDotNet

The following changes make MpfrDotNet better suited to verified code. They are not required by the translation, except the first one, which the bank account demo of the Demo solution needs:
1. Add `mpz_t Floor()`, `mpz_t Ceiling()` and `mpz_t Truncate()` to `mpq_t`, computed with `mpz_fdiv_q`, `mpz_cdiv_q` and `mpz_tdiv_q` of the numerator by the denominator.
2. Release the native memory in the finalizers of `mpq_t`, `mpz_t`, `mpf_t` and `mpfr_t` (see [Disposal](#disposal)).
3. Make the conversion from `double` to `mpq_t` explicit, since it silently gives the exact binary value: `mpq_t rate = 0.03;` is 0.0299999999999999988897769753748….
4. Add an implicit conversion from `long` to `mpq_t`, so that C# doesn't route it through `double`.
5. Consider making `canonicalize` default to `true`, or adding factory methods that always canonicalize.

## Work To Do

### Framework

1. Add the external value types to the framework manifest, with the supported versions of MpfrDotNet.
2. Declare the framework functions of the supported members.

### Translation Library

3. Translate `mpq_t` and `mpz_t`, and their nullable forms, to `real`, `int` and `Nullable`.
4. Translate the operators, the compound assignments, the supported members, the constructors and the conversions.
5. Parse the constant strings, convert the constant doubles to their exact value, and check that the constant fractions are canonical.
6. Translate `Dispose` and the `using` declarations and statements on these types as having no effect.
7. Report the unsupported members with a new unsupported feature code, for example `UnsupportedRationalMember`, whose message names the member and suggests an alternative where there is one, such as `canonicalize: true` or `new mpq_t(value, 1UL, canonicalize: true)`.

### Specification

8. Specify the external value types in the framework specification, and the translation in a new section of the translation library specification, with the new unsupported feature code and its documentation page.

### Tests

9. Unit tests of the translation of each construct.
10. Verification tests: exact postconditions that must verify, such as `(a + b) - b == a`, and errors that must be reported, such as a division by a value that can be zero, or a conversion to `long` out of range.
11. Differential tests against MpfrDotNet: the canonical form of constant fractions, the parsing of constant strings, the sign of `CompareTo`, and the floor division with a positive divisor.

## Open Questions

+ Use after disposal: is the trusted assumption acceptable for a first version, or should a use after `Dispose` be a verification error from the start?
+ Should `mpq_t` and `mpz_t` be supported only once the changes to MpfrDotNet are released, so that the verified code doesn't depend on the conversions that this proposal rejects?
+ Is the external value type mechanism worth generalizing, for other types that behave as values, such as `System.Numerics.BigInteger`, which is a structure and maps to `int` the same way?
