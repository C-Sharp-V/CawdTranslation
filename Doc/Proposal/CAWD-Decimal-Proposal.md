# Contract Analysis With Dafny - Decimal - Proposal

This document proposes how the translation library and the CAWD framework could support `decimal` ([#108](https://github.com/C-Sharp-V/CawdTranslation/issues/108)). It is not part of the specification: once accepted, its content is meant to be written into the [translation library specification](../CAWD-TranslationLibrary-Specifications.md) and the [framework specification](../CAWD-Framework-Specifications.md).

Status: accepted 2026-12-30, and written into the two specifications.

## Summary

`decimal` is translated to a Dafny type whose values are the real numbers that a `decimal` represents exactly. Literals such as `0.1m` are exact. An operation computes the exact result, then rounds it with a function of which Dafny knows only some properties, as for `double`.

An operation that can overflow is a verification error, as for integers, since .NET throws `OverflowException` in `checked` and `unchecked` code.

Dafny knows that sums and differences of amounts with a limited number of decimals are exact. C# code states this limit with `decimal.Round(amount, 2) == amount`:

```cs
/// <precondition cref="ArgumentException" condition="decimal.Round(amount, 2) == amount">The amount has a fraction of a cent.</precondition>
```

## Behavior of .NET

This section is informative. A `decimal` is ±*m* · 10<sup>−*s*</sup>, with 0 ≤ *m* < 2<sup>96</sup> and 0 ≤ *s* ≤ 28. The following model was compared with .NET 10.0.16 on about 1.5 million random pairs of values for each operation, including values near the limits:

> The exact result is rounded to nearest, ties to even, with the largest number of decimals, at most 28, for which *m* < 2<sup>96</sup>. If there is none, the operation throws `OverflowException`.

| Operation | Differences |
|-----------|-------------|
| `+`, `-`, `*`, `/` | None |
| `Floor`, `Ceiling`, `Truncate`, `Round` to even and away from zero | None |
| `<`, `==`, `CompareTo`, `Equals` | None |
| `%` | 304: .NET can throw `OverflowException` although the exact remainder is a `decimal`, as for `7922816251426433759354395033.4m % 0.000005m` |

A division and a remainder by zero throw `DivideByZeroException`. A cast to an integer type out of its range throws `OverflowException`, even in an `unchecked` expression.

## The Model

### Type

The framework declares the newtype `decimal128`, with a fixed name:

```dafny
newtype decimal128 = x: real | IsDecimal(x) witness *
```

`IsDecimal(x)` is defined, not trusted: there is an *s* from 0 to 28 such that *x* has at most *s* decimals, `HasDecimals(x, s)`, and |*x*| · 10<sup>*s*</sup> < 2<sup>96</sup>. Both predicates are opaque, so that Dafny doesn't unfold them in the proofs of users.

+ The default value is 0.
+ `decimal?` is `Nullable<decimal128>`.
+ Trailing zeros are not represented: `1.0m` and `1.00m` are the same value, as for `==` in C#.
+ Negative zero is not represented, as for `double`. The members that show it are excluded.

### Rounding

`RoundDecimal(x)` has no body. *T* = 2<sup>96</sup> − 1/2 is the overflow threshold: `decimal.MaxValue + 0.4m` is `decimal.MaxValue`, and `decimal.MaxValue + 0.5m` overflows.

| # | Property | Status |
|---|----------|--------|
| D1 | If \|*x*\| < *T*, the result is a `decimal`; otherwise the operation overflows. | Trusted |
| D2 | A value that a `decimal` represents is unchanged. | Trusted |
| D3 | The rounding preserves order. | Trusted |
| D4 | The error is at most 5 · 10<sup>−29</sup>, or at most 5 · \|*x*\| / *T*. | Trusted |
| D5 | If *x* and *y* have at most *s* decimals, so do *x* + *y* and *x* − *y*. | Proven |
| D6 | A value with at most *s* decimals, below 2<sup>96</sup> · 10<sup>−*s*</sup> in absolute value, is a `decimal`. | Proven |

D5, D6 and D2 give the exact sums: with 2 decimals, a sum is exact up to about 7.9 · 10<sup>26</sup>.

## Translation

### Constants

A constant is translated to `LiteralDecimal(<<v>>, <<s>>)`, with its exact value and its number of decimals without trailing zeros: `0.10m` gives `LiteralDecimal(0.1, 1)`. This includes the constants that C# converts from an integer type, and `decimal.MaxValue`, `MinValue`, `One`, `Zero` and `MinusOne`.

### Operators

| C# | Precondition checked by Dafny | Result |
|----|-------------------------------|--------|
| `x + y`, `x - y`, `x * y` | The exact result is below *T* in absolute value | The rounded exact result |
| `x / y` | The same, and *y* ≠ 0 | The rounded exact result |
| `-x`, `+x` | None | Exact |
| `<`, `<=`, `>`, `>=`, `==`, `!=` | None | The comparison of the values |

The compound assignments, `++`, `--` and the operators on `decimal?` follow the same rules. `%` is not supported.

The postconditions of `+` and `-` state D5, and that the result is on the same side of the first operand as the exact result: adding a positive amount never lowers a balance, even if the sum is rounded.

### Conversions

| Conversion | Translation |
|------------|-------------|
| An integer type or `char` to `decimal` | Exact |
| `decimal` to an integer type or `char` | The value truncated toward zero. Dafny checks that it is in the range of the type, also in an `unchecked` expression |
| `float` or `double` to and from `decimal`, and an enum to and from `decimal` | Not supported |

.NET keeps only 15 significant digits when it converts a `double` to a `decimal`: `(decimal)(1 / 3.0)` is `0.333333333333333`. This is not a rounding to nearest of the model.

### Members

Supported:
+ `decimal.Round` and `Math.Round`, with or without a number of decimals, to even, the default, or with the constant `MidpointRounding.ToEven` or `MidpointRounding.AwayFromZero`. The number of decimals must be from 0 to 28.
+ `Floor`, `Ceiling` and `Truncate` of `decimal` and `Math`.
+ `Math.Abs`, `Min`, `Max` and `Sign`.
+ `Equals(decimal)`, `CompareTo(decimal)`, and `Add`, `Subtract`, `Multiply`, `Divide` and `Negate`, as the operators.
+ The helpers of `ArgumentOutOfRangeException`, except `ThrowIfNegative`, which throws for negative zero, as for `double`: `ThrowIfLessThan(x, 0)` is its replacement.

These results are all exact, except those of the four methods that are operators.

Not supported: `ToString`, `Parse`, `GetBits`, `Scale`, `IsNegative`, `Remainder`, `GetHashCode` and the other members.

## Prototype

The model was written in Dafny. It proves D5 and D6, and the following programs:
+ The sum of a list of amounts in cents is exact, and is an amount in cents.
+ An account: a deposit of an amount in cents adds exactly this amount, and a deposit of any positive amount never lowers the balance.
+ A tax of 19%, `decimal.Round(price * 0.19m, 2)`, is an amount in cents, within half a cent of the exact tax, plus a margin of 10<sup>−7</sup> for the rounding of the product.
+ `0.1m + 0.2m == 0.3m`, which is false for `double`.

Dafny rejects the wrong programs: a sum without limit, a sum of any amounts considered as exact, a product of two unknown amounts considered as exact, and `false`.

## Limits

+ The amounts must have a limit, given by a precondition or by an invariant of the type, or Dafny reports a possible overflow.
+ A product of two unknown amounts is hard for Dafny. A product with a constant is not.
+ The product of an amount in cents and a constant is not known to be exact, only close: the number of decimals of a product could be added later.

## Tests

+ The comparison with .NET above, with the exact values computed on integers, is a differential test of the framework, as for `double`. It checks D1 to D4 on the same values.
+ End-to-end tests of the programs above, and of code that must not verify.
