# Contract Analysis With Dafny - Math - Proposal

This document proposes how the CAWD framework could support all the methods of `System.Math` and `System.MathF` ([#112](https://github.com/C-Sharp-V/CawdTranslation/issues/112)). It is not part of the specification: once accepted, its content is meant to be written into the [translation library specification](../CAWD-TranslationLibrary-Specifications.md) and the [framework specification](../CAWD-Framework-Specifications.md).

Status: accepted 2026-12-31, and written into the two specifications.

## Summary

The framework declares 23 methods of `System.Math` and 8 of `System.MathF` today. This proposal adds the 97 and 36 others:

+ Their contracts are in the contract catalog, written by hand (source `Manual`). There is no new Dafny model.
+ The 31 methods of today keep their model, which says more than a contract can: their exact value.
+ Most methods are framework functions: they can be used in contract conditions, such as `result == Math.Sqrt(x)`, and two calls with the same arguments give the same result.
+ Dafny learns three more facts about `*`, `-` and `/` on `double` and `float`. They are proved, not trusted.

## Rules for the Contracts

1. A precondition only prevents an exception. `Math.Sqrt(-1)` is valid code that returns NaN, so it is not rejected.
2. NaN is described by the postconditions, both when an argument is NaN and when the method produces it.
3. The postconditions give the range of the result when it is known.
4. The result can be infinite. A postcondition says when it is finite, if this is simple.
5. A postcondition is true for the C# code itself: the text of the condition, compiled and run after the call, gives `true`.

For example, `Sqrt`:

```cs
d >= 0 ? result >= 0 : double.IsNaN(result)
!(d >= 0 && d <= 1) || (result >= d && result <= 1)
!(d >= 1) || (result >= 1 && result <= d)
!double.IsFinite(d) || !double.IsInfinity(result)
```

## Functions and Methods

A framework function gives the same result for equal arguments. The model of `double` has no negative zero, so 0.0 and −0.0 are equal arguments. A method whose result depends on the sign of zero cannot be a function, or Dafny could prove something false:

| Declared as | Methods | In a condition |
|-------------|---------|----------------|
| Dafny method | `Atan2`, `CopySign`, `Pow`, `ReciprocalEstimate`, `ReciprocalSqrtEstimate` | Not supported |
| Dafny method | `DivRem` and `BigMul` with an `out` parameter | Not supported |
| Framework function | All the others | Supported |

For example, `Math.Atan2(0.0, -1)` is π and `Math.Atan2(-0.0, -1)` is −π. Each call of `Atan2` gives a result that satisfies the postconditions, but Dafny doesn't know that two calls give the same result. Code that needs it keeps the result in a variable.

## Contracts

*T* is `double` or `float`, and π is `Math.PI` or `MathF.PI`. The parameter is *x* here, and has its .NET name in the catalog. "Sign of *x*" means: `result >= 0` if `x >= 0`, and `result <= 0` if `x <= 0`.

### One Floating-Point Argument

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

### Several Arguments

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

`Clamp` with a NaN bound doesn't throw. The catalog has the precondition `max >= min` today, which rejects it. It is kept for the integer types and `decimal`, where it is the same.

.NET 11 accepts more than 15 digits in `Round`. The precondition remains that of .NET 10, which is the version of the framework.

### Integers and Decimal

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

## Operators

`Math.Sqrt((x * x) + (y * y))` is not NaN, but Dafny cannot prove it today. The model of `*`, `-` and `/` gets these postconditions, for both types:

| Expression | Fact |
|------------|------|
| `x * x` | ≥ 0 if *x* is not NaN |
| `x - y` | ≥ 0 if *x* and *y* are finite and *x* ≥ *y*, and ≤ 0 if *x* ≤ *y* |
| `x / y` | ≥ 0 if *x* ≥ 0 and *y* > 0 is finite |

Each one is proved from the properties of the rounding that the model already has.

## Prototype

The builder and the translator were changed on a local branch, with a copy of the catalog that has these contracts:

+ The conditions were run against .NET 10.0.16 and 11.0.1, about 4.8 million calls each. None is false. This found a mistake in the first version of `DivRem`, for the minimum value, that a review had not seen.
+ The builder declares all 120 methods of `System.Math` and all 44 of `System.MathF`, none excluded, and Dafny accepts the library.
+ Every condition is translated, except the exact product of `BigMul` (see [Translator](#translator)).
+ 12 samples that must be proved are proved, such as `Math.Sqrt(Math.Sqrt(x))`, `result == Math.Sqrt(x)` in a postcondition and `Math.Sqrt` in a property. 8 that must be refused are refused, including two calls of `Atan2` considered equal, and `false` after calls to most of the methods.
+ The three facts of [Operators](#operators) were proved in a separate Dafny file. They are not in the prototype yet.

## Changes

### Contract Catalog

The contracts of `System.Math` and `System.MathF`, in a new version of the package. The version of CawdTranslation that supports this proposal references it, so the catalog must be published first.

### Framework Builder

A type that has a Dafny model excludes the members that the model doesn't declare. A model can now ask for them, with a comment at the place where they are inserted:

```dafny
    // <members of System.Math>
```

+ The builder generates the declaration of each missing member from .NET's metadata and the catalog, as for a type without model: a function if the manifest lists it as a framework function, and otherwise a method.
+ A type whose model has no such comment works as before.
+ The audit report lists the conditions of these members that cannot be translated, as for the types without model. A condition that uses a member that the framework doesn't have, such as `nint.MinValue`, is listed there too: today the builder stops with an unhandled exception.

### Translator

Nothing changes for the calls: the translator reads in the manifest whether a member is a function. `CAWD1002` is no longer reported for these methods.

In a condition of the catalog, an explicit conversion between integer types is refused, since it can overflow. A conversion to a type that contains all the values, such as `(long)a` for an `int`, becomes accepted: `BigMul` needs it, for `result == (long)a * b`.

## Tests

The contracts are trusted: a wrong one could let Dafny prove something false.

+ **Differential test.** Each condition is compiled as C# and run against the real method, on special values (0, −0, infinities, NaN, the smallest and largest values, the values next to 1) and random values. The conditions are read from the catalog, so that the test follows any change. It also checks that a call that meets the precondition doesn't throw, and that a function doesn't depend on the sign of zero.
+ **End-to-end tests** of code that must be proved, and of code that must be refused, including `false` after calls to all the methods.
+ Tests of the builder, without Dafny, for the comment and for the members it generates.

## Limits

+ The framework is built with the default size of `nint`, 64 bits. The overloads that take `nint` or `nuint` are not usable with `NativeIntegerSize` set to `Bits32`: the types are different in Dafny, which reports an error.
+ A result that can be infinite remains difficult: `Math.Sin(Math.Exp(x))` can be NaN, and `double.IsFinite` before the call is the simple answer.
+ Exact values are not known: Dafny cannot prove `Math.Sqrt(4) == 2`, nor that `Math.Sin` is increasing on an interval.
+ `Math.Sqrt(x) * Math.Sqrt(x)` is not known to be close to *x*.
