# Contract Analysis With Dafny - Floating Point - Proposal

This document proposes how the translation library and the CAWD framework could support `float` and `double`. It is not part of the specification: once accepted, its content is meant to replace the [Floating Point](../CAWD-TranslationLibrary-Specifications.md#floating-point) section of the Future Features of the [translation library specification](../CAWD-TranslationLibrary-Specifications.md), and to be written into the relevant sections of that specification and of the [framework specification](../CAWD-Framework-Specifications.md).

Status: proposal, 2026-11-24, revised 2026-11-25 after review, with the open questions decided.

## Summary

`float` and `double` are translated to framework types that represent every IEEE 754 value except negative zero: finite values, positive and negative infinity, and NaN. The arithmetic operators `+`, `-`, `*` and `/` give the IEEE 754 result, including infinities and NaN, with one exception: a division by zero is a verification error, as it is for integers.

The rounding of a finite result is not computed. It is represented by an opaque function, `Round64` for `double` and `Round32` for `float`, of which Dafny knows only a few properties that hold for IEEE 754 rounding: it preserves order, its error is bounded, it leaves representable values unchanged, and it overflows to an infinity above a fixed threshold. Since every property is true of the real rounding, what Dafny proves holds for the C# code. The verification is incomplete: some true properties cannot be proven, such as the exact value of `0.1 + 0.2`.

The functions whose result is not a simple rounding of an exact operation, such as `Math.Sqrt`, `Math.Pow`, `Math.Exp`, `Math.Log` and the trigonometric functions, are not supported.

## Background

This section is informative.

### Why Not Dafny's Floating-Point Types

Dafny 4.11.0, the latest stable release, published on 2025-08-25, has no floating-point type. The `fp64` and `fp32` types were merged later, in [dafny-lang/dafny#6323](https://github.com/dafny-lang/dafny/pull/6323) (2025-11-07) and [#6400](https://github.com/dafny-lang/dafny/pull/6400) (2025-12-08), and are only available in nightly builds. The description of the follow-up pull request, [#6514](https://github.com/dafny-lang/dafny/pull/6514), states that the merged support is verification-only and that the verifier could prove false statements about its own model, for example through the conversion to `int` and the definition of `<`. That pull request, which fixes them and adds the compilation to C#, has been an open draft with no activity since 2026-08-29, as of 2026-11-24.

CAWD can therefore not rely on these types now. The design below keeps every use of floating point behind functions of the framework (see [Replacing The Model Later](#replacing-the-model-later)), so that the framework can switch to native types once a stable release of Dafny supports them soundly.

### Why Not Dafny's `real` Directly

Dafny's `real` represents exact rational numbers. Translating `double` to `real` would let Dafny prove properties that are false for the C# code:
+ Rounding: above 2<sup>53</sup>, consecutive doubles are 2 or more apart, so `1e16 + 1.0 == 1e16` is true in C#. With `real`, Dafny proves `x + 1 > x` for every `x`. For `float`, the limit is 2<sup>24</sup>: `16777216f + 1f == 16777216f`.
+ Literals: the literal `0.1` is 1/10 as a `real`, but the nearest double, 0.1000000000000000055511151231257827…, in C#. With `real`, `0.1 + 0.2 == 0.3` is provable, while it is false in C#.
+ Overflow: `double.MaxValue + double.MaxValue` is `+Infinity` in C#, and a finite value as a `real`.
+ Special values: `real` has no infinity and no NaN.

The exact value of a `real` is still useful: the model below computes the exact result of an operation as a `real`, and only its rounding is opaque.

## Platform Assumption

The C# specification allows floating-point operations to be performed with a higher precision than the type of the result. The model assumes the behavior of .NET on x64 and ARM64, the platforms of the CAWD tools: each operation on `float` or `double` is performed in the precision of its type, rounded to nearest with ties to even, and the JIT compiler does not contract a multiplication and an addition into a fused multiply-add.

## The Model

### Types

The framework declares a type for `double`, named `float64` in Dafny and `F64` in this document, and a type for `float`, `float32` in Dafny and `F32` in this document. As `int32` or `char16`, these names are fixed Dafny names (see the [Identifiers](../CAWD-TranslationLibrary-Specifications.md#identifiers) section), and so are the names of the functions of this proposal, such as `Round64`, `Literal64` or `Saturate64_int32`.

```dafny
datatype F64 = Finite(v: real) | PosInf | NegInf | NaN
```

The `v` of a `Finite` value is always a value that a `double` can represent exactly: a representable value. The framework declares an opaque predicate `IsRepresentable64(v: real)`, and the type is restricted to values whose `v` satisfies it, for example with a subset type. This restriction is required for soundness: without it, `Finite(0.1)` would be a value of the type, and the property that rounding leaves representable values unchanged would be false for it.

Negative zero is not represented: `-0.0` is `Finite(0.0)`. With the operations of this proposal, the sign of a zero cannot be observed. `-0.0 == 0.0` is true and `(-0.0).Equals(0.0)` is true. The operations that would expose it are excluded: a division by zero is a verification error (see [Division](#division)), and `double.IsNegative`, `Math.CopySign`, `BitConverter`, `ToString` and the other formatting members are not supported.

`F32` is declared the same way, with `IsRepresentable32`. Every value representable as a `float` is representable as a `double` (R9).

The types are used as the other value types of the specification:
+ The default value of `float` and `double`, for fields, array elements, `default` and `FirstOrDefault`, is `Finite(0.0)`. The subset type has `NaN` as its witness.
+ `float?` and `double?` are translated to `Nullable<F32>` and `Nullable<F64>` (see the [Nullable Value Types](../CAWD-TranslationLibrary-Specifications.md#nullable-value-types) section).
+ Both types support Dafny's `==`, so they can be type arguments, such as in `List<double>`, and fields of records and structures.

### Rounding

The framework declares an opaque function `Round64(x: real): F64`, the IEEE 754 binary64 rounding to nearest with ties to even, and the following properties, as axioms or as postconditions of a function without body. *T*<sub>64</sub> is the overflow threshold, 2<sup>1024</sup> − 2<sup>970</sup>: half a unit in the last place above `double.MaxValue`, which is 2<sup>1024</sup> − 2<sup>971</sup>. Under ties to even, a value at the threshold rounds to infinity, since the last bit of the significand of `double.MaxValue` is 1.

| # | Property | Statement |
|---|----------|-----------|
| R1 | Overflow | If \|*x*\| ≥ *T*<sub>64</sub>, `Round64(x)` is `PosInf` if *x* > 0 and `NegInf` otherwise. If \|*x*\| < *T*<sub>64</sub>, `Round64(x)` is `Finite`. |
| R2 | Representable values | If `IsRepresentable64(x)`, then `Round64(x) == Finite(x)`. |
| R3 | Integers | Every integer *n* with \|*n*\| ≤ 2<sup>53</sup> is representable. |
| R4 | Symmetry | `Round64(-x)` is the negation of `Round64(x)` (see [Negation](#negation-and-absolute-value)). |
| R5 | Monotonicity | If *x* ≤ *y* and both results are finite, then `Round64(x).v <= Round64(y).v`. |
| R6 | Error bound | If \|*x*\| < *T*<sub>64</sub>, then \|`Round64(x).v` − *x*\| ≤ \|*x*\| · 2<sup>−53</sup> + 2<sup>−1075</sup>. |
| R7 | Integral parts | If `IsRepresentable64(x)`, then *x*`.Floor` is representable, and so is −(−*x*)`.Floor`. |
| R8 | Negation | If `IsRepresentable64(x)`, then `IsRepresentable64(-x)`. |
| R9 | Float to double | If `IsRepresentable32(x)`, then `IsRepresentable64(x)`. |
| R10 | Binary values | If \|*m*\| < 2<sup>53</sup> and −1074 ≤ *k* ≤ 971, then `IsRepresentable64(m · 2^k)`. These are the finite doubles. R3 follows from it, and is proven rather than trusted. |

R8 is needed by the negation and by `Math.Abs`, whose results are built with `Finite` (see [Negation](#negation-and-absolute-value)): without it, Dafny could only derive the representability of `-x` from R4, R2 and the type of the result of `Round64`. R9 is needed by the exact conversion from `float` to `double` (see [Conversions](#conversions)).

The relative term of R6 is the unit roundoff of binary64. The absolute term, half of `double.Epsilon`, covers the subnormal numbers, where the relative error is not bounded.

For `float`, `Round32` has the same properties, except R9, with *T*<sub>32</sub> = 2<sup>128</sup> − 2<sup>103</sup> (`float.MaxValue` is 2<sup>128</sup> − 2<sup>104</sup>), the integers up to 2<sup>24</sup> in R3, and the error bound \|*x*\| · 2<sup>−24</sup> + 2<sup>−150</sup> in R6.

In the first version, R5 is not given to Dafny as a quantified property over two values, which could cause many instantiations. It is declared as a lemma with the `{:axiom}` attribute and no trigger, `lemma {:axiom} Monotonic64(x: real, y: real)`, which Dafny uses only where it is called. Each rounding operator calls it in its body, for its operands, which are representable: if the exact result *s* of an operator, such as *x* + *y* for an addition, is finite once rounded, the postcondition of the operator states, for each operand *r* that is `Finite`, that *r* ≤ *s* implies *r* ≤ `result.v`, and that *s* ≤ *r* implies `result.v` ≤ *r*. Dafny proves these postconditions from the lemma and R2, so that the trusted part of the model is limited to properties R1 to R9 and the literal functions. The general form is added only if a test case needs it and the verification time allows it.

The following is informative. These properties are enough for many useful proofs. For example, with `a >= 0` and `b >= 0`, the exact sum `a + b` is at least `a`, so by the postcondition of the addition, which follows from R5 and R2, the rounded sum is at least `a`, or is `PosInf` by R1. Dafny therefore proves `result >= a`. It cannot prove `result > a` with `b > 0`, which is false for `a = 1e16` and `b = 1`.

### Soundness Of The Properties

Every property must be a true statement about IEEE 754 rounding: a single false property makes the whole verification unsound, since Dafny could then prove anything. Each property is documented with a justification in the framework, and is checked against .NET by the tests (see [Tests](#tests)). The properties are deliberately weak: a stronger property, such as an exact characterization of `IsRepresentable64`, is added only if a test case needs it and it is shown to be true.

### Arithmetic Operators

Each operator is a framework function that reads no mutable state, with the IEEE 754 result for the special values. The tables give `F64`; `F32` uses `Round32` instead of `Round64`.

#### Addition

| `a` | `b` | `a + b` |
|-----|-----|---------|
| `NaN` | any | `NaN` |
| any | `NaN` | `NaN` |
| `PosInf` | `NegInf` | `NaN` |
| `NegInf` | `PosInf` | `NaN` |
| `PosInf` | `PosInf` or `Finite` | `PosInf` |
| `Finite` | `PosInf` | `PosInf` |
| `NegInf` | `NegInf` or `Finite` | `NegInf` |
| `Finite` | `NegInf` | `NegInf` |
| `Finite(x)` | `Finite(y)` | `Round64(x + y)` |

A finite sum can overflow to an infinity, through R1: this is not a verification error.

#### Subtraction

`a - b` is defined as `a + (-b)`. Rounding to nearest is symmetric, so this is the IEEE 754 result.

#### Multiplication

| `a` | `b` | `a * b` |
|-----|-----|---------|
| `NaN` | any | `NaN` |
| any | `NaN` | `NaN` |
| an infinity | `Finite(0.0)` | `NaN` |
| `Finite(0.0)` | an infinity | `NaN` |
| an infinity | an infinity, or a nonzero `Finite` | The infinity whose sign is the product of the signs |
| a nonzero `Finite` | an infinity | The infinity whose sign is the product of the signs |
| `Finite(x)` | `Finite(y)` | `Round64(x * y)` |

#### Division

A division whose right operand is `Finite(0.0)` is a verification error, whatever the left operand, as for integers. This keeps negative zero out of the model, at the cost of rejecting code that relies on a division by zero to get an infinity. Dafny reports an error if it cannot prove that the right operand is not zero. In C#, the result would be an infinity whose sign depends on the sign of the zero, or NaN, and the model has no negative zero.

| `a` | `b` | `a / b` |
|-----|-----|---------|
| `NaN` | any | `NaN` |
| any | `NaN` | `NaN` |
| an infinity | an infinity | `NaN` |
| an infinity | a nonzero `Finite` | The infinity whose sign is the product of the signs |
| `Finite` | an infinity | `Finite(0.0)` |
| `Finite(x)` | a nonzero `Finite(y)` | `Round64(x / y)` |

#### Remainder

The `%` operator on `float` and `double` is not supported in this version. Its result is always exact, but the model would need one more property, that the remainder of two representable values is representable, and a sign rule for a zero result.

#### Negation And Absolute Value

Unary `-` maps `NaN` to `NaN`, `PosInf` to `NegInf` and back, and `Finite(x)` to `Finite(-x)`, which is a value of the type by R8. `Math.Abs` maps both infinities to `PosInf`, `NaN` to `NaN`, and `Finite(x)` to `Finite(|x|)`. Both are exact. Unary `+` is the identity.

#### Compound Assignments, Increments And Decrements

They follow the rules of the specification for the integer types: `x += y` computes `x + y` with the operator above, and `x++` computes `x + 1`.

### Comparisons And Equality

A comparison never produces NaN, so each comparison operator is defined for every pair of values:
+ `<`, `<=`, `>` and `>=` are false if either operand is `NaN`. Otherwise they order `NegInf` below every `Finite` value, and `PosInf` above, and compare the `v` of two `Finite` values.
+ `==` is false if either operand is `NaN`, so `x == x` is false for NaN. Otherwise it is true if both operands are the same infinity, or two `Finite` values with the same `v`.
+ `!=` is the negation of `==`.

The `==` and `!=` operators are translated to these framework functions, not to Dafny's `==`. In contrast, `double.Equals` considers NaN equal to itself, as Dafny's `==` on the datatype does, and considers `-0.0` equal to `0.0`, which the model doesn't distinguish anyway. So `Equals`, `EqualityComparer<double>.Default`, and therefore the generated equality of a record with a `double` field, are translated with Dafny's `==`.

The patterns follow the same split: a constant pattern, such as `x is double.NaN` or `x is 0.5`, uses `Equals` and is translated with Dafny's `==`, while a relational pattern, such as `x is > 0`, uses the comparison operators.

### Literals And Constants

An expression of type `float` or `double` that has a constant value, as given by the semantic model, is translated to that value, as for the other types of the [Constants](../CAWD-TranslationLibrary-Specifications.md#constants) section. This applies to literals, to constants such as `double.MaxValue` or `double.NaN`, which are `const` fields in .NET, to `const` fields and local constants of the compilation, and to constant expressions such as `0.1 + 0.2`, whose value Roslyn computes with IEEE 754 arithmetic, the result of .NET at run time. The parts of the expression are not translated.

The value is translated as follows:
+ NaN and the infinities give `NaN`, `PosInf` and `NegInf`.
+ A finite value gives `Literal64(<<v>>, <<m>>, <<k>>)`, where *v* is its exact value, written in decimal, and *m* and *k* are the integers such that *v* = *m* · 2<sup>*k*</sup>, with *m* odd unless *v* is zero: `0.1` becomes `Literal64(0.1000000000000000055511151231257827021181583404541015625, 3602879701896397, -55)`. The exact value of a `double` always has a finite decimal expansion, since its denominator is a power of two. The translation library computes *m* and *k* from the bits of the value, as given by `BitConverter`. Negative zero gives `Literal64(0.0, 0, 0)`.

Since `IsRepresentable64` is opaque, Dafny cannot prove that such a value is representable from the value alone. `Literal64` is a function with a body, whose precondition requires \|*m*\| < 2<sup>53</sup>, −1074 ≤ *k* ≤ 971 and *v* = *m* · 2<sup>*k*</sup>: Dafny checks it on the literals, and the body applies property R10 to return `Finite(v)`. `Literal32` is the same for `float`, with \|*m*\| < 2<sup>24</sup> and −149 ≤ *k* ≤ 104. 2<sup>*k*</sup> is computed from two tables of literals, 2<sup>*i*</sup> for *i* < 64 and 2<sup>64*j*</sup> for *j* < 17, since Dafny doesn't evaluate a recursive function on literals deep enough. A wrong literal fails the verification, rather than making it unsound.

The following is informative. A trusted function `Literal64(v: real)` whose postcondition is `Finite(v)` would be unsound: its axiom, that every real is representable, contradicts R1 and R2 for a value above the overflow threshold.

The framework doesn't need to declare the constants of `double` and `float`, such as `MaxValue`, `Epsilon`, `NaN`, `PositiveInfinity` and `NegativeInfinity`: their uses are constant expressions.

The following is informative. Because of this rule, `0.1 + 0.2 == 0.3` is the constant `false` in C#, and is translated to `false`: Dafny never sees the addition. Rounding is only modeled for values that are not known at compile time.

### Conversions

| Conversion | Translation |
|------------|-------------|
| An integer type to `double` | `Round64(n as real)`. Exact for every integer type up to 32 bits, by R3. Rounded for `long`, `ulong`, `nint` and `nuint` above 2<sup>53</sup>. |
| An integer type to `float` | `Round32(n as real)`. Exact up to 2<sup>24</sup>, by R3. |
| `char` to `float` or `double` | As the integer conversion of its code unit. |
| `float` to `double` | Exact: `Finite(x)` stays `Finite(x)`, and the special values are kept. |
| `double` to `float` | `Round32(x)` for `Finite(x)`. The special values are kept. |
| `float` or `double` to an integer type or `char` | The value truncated toward zero, `x.Floor` for *x* ≥ 0 and −(−*x*)`.Floor` otherwise. Dafny reports an error if it cannot prove that the operand is finite and that the truncated value is in the range of the target type. |

C# throws `OverflowException` for an out-of-range conversion to an integer type in a checked context. In an unchecked context, .NET 9 and later saturate the result, and convert NaN to 0. The translation follows the rule of the integer conversions (see the [Checked and Unchecked Expressions](../CAWD-TranslationLibrary-Specifications.md#checked-and-unchecked-expressions) section): the conversion is a verification error in both contexts, except for a cast written in an `unchecked` expression, outside of lambdas, which saturates as .NET does. Such a cast is translated to `Saturate64_<<t>>(<<value>>)`, or `Saturate32_<<t>>(<<value>>)` for a `float` operand, where *t* is the translated target type. For each integer type *t* and for `char16`, the framework declares these functions: they give 0 for `NaN`, the minimum value of *t* for `NegInf` and for a value below it once truncated, the maximum value of *t* for `PosInf` and for a value above it once truncated, and the truncated value otherwise. For the types of 8 and 16 bits and `char16`, .NET saturates to the range of `int32` instead, then keeps the low bits of the result, as the CLI instructions `conv.i1` to `conv.u2` do: 128.0 gives −128 as `int8`, and `PosInf` gives −1 (found by the differential tests). They read no mutable state and have no precondition.

The usual arithmetic conversions of C#, such as `int` to `double` in `i * 0.5`, are the implicit conversions of this table.

### Supported Members

`System.Double`, `System.Single`, `System.Math` and `System.MathF` are modeled types of the framework (see the Dafny Models section of the [framework specification](../CAWD-Framework-Specifications.md)): their models declare only the members listed below, and the builder adds their other public members to the excluded methods, so that a use of one of them is reported as for any other member that the framework doesn't declare. Without these models, the builder would generate a declaration without contract for each of these members, such as `Math.Sqrt`, once `double` can be translated.

A public method of another declared type that uses `float` or `double`, such as a method with a `double` parameter, is generated as any other method of that type, without a contract: Dafny knows nothing of its result, which is sound.

The framework declares the following members, as framework functions that read no mutable state and have no precondition, except `Math.Sign`, for `double` and for `float`. For `float`, both the `Math` overloads that take `float`, such as `Math.Abs(float)`, and the `MathF` methods are declared:
+ `double.IsNaN`, `double.IsFinite`, `double.IsInfinity`, `double.IsPositiveInfinity`, `double.IsNegativeInfinity`.
+ `double.Equals(double)`.
+ `Math.Abs` (see [Negation](#negation-and-absolute-value)).
+ `Math.Min` and `Math.Max`: NaN if either operand is NaN, otherwise the smaller or the larger operand.
+ `Math.Floor`, `Math.Ceiling` and `Math.Truncate`: the special values are unchanged, and a `Finite` value gives the `Finite` value of its integral part, which is representable by R7.
+ `double.CompareTo(double)`: `0` if both operands are `NaN`, `-1` if only the left operand is `NaN`, `1` if only the right operand is `NaN`, and otherwise `-1`, `0` or `1` according to the order of the comparison operators. It is consistent with `Equals`.
+ `Math.Sign`: `-1`, `0` or `1` according to the sign of the value, for a value that is not `NaN`. .NET throws `ArithmeticException` for `NaN`: the method has the precondition `!double.IsNaN(value)`, with `ArithmeticException` as its exception type.
+ `Math.Round(double)`: the special values are unchanged, and a `Finite` value gives the nearest integer, with ties to even. The result is the floor or the ceiling of the value, which are representable by R7. The overloads with a number of digits or a `MidpointRounding` argument are not supported.
+ `double.IsNormal` and `double.IsSubnormal`: a `Finite` nonzero value is normal if its absolute value is at least 2<sup>−1022</sup>, and subnormal otherwise. The special values and zero are neither. For `float`, the threshold is 2<sup>−126</sup>. These members need no new property: the threshold is a constant of the function.

The other members of `float` and `double` are not supported, in particular:
+ `Math.Sqrt`, `Math.Cbrt`, `Math.Pow`, `Math.Exp`, `Math.Log` and its variants, the trigonometric and hyperbolic functions, and `Math.FusedMultiplyAdd`. Except for `Sqrt` and `FusedMultiplyAdd`, .NET computes them with the mathematical library of the platform, which doesn't guarantee correct rounding, so there is no precise result to model. `Sqrt` is correctly rounded, but its model needs a square root on `real`, a nonlinear property that makes the verification slow and unpredictable.
+ `double.IsNegative`, `Math.CopySign`, `BitConverter` and the bit conversions, which expose the sign of zero or the encoding.
+ `ToString`, `Parse`, `TryParse` and the formatting and parsing members.

## Replacing The Model Later

The translated code uses only the functions and types of the framework: the operators, the comparisons, the conversions, the literals and the members. Nothing in the translation depends on how they are defined. When a stable release of Dafny supports `fp32` and `fp64` soundly, with the fixes of [#6514](https://github.com/dafny-lang/dafny/pull/6514) or equivalent, the framework can define `F64` as `fp64` and implement the functions with the native operations, with `==` translated to `fp64.Equal`. The verification then becomes complete for the supported operations, and the translation library changes little.

## Work To Do

### Framework

1. Declare `F64` and `F32`, the representability predicates, and `Round64` and `Round32` with properties R1 to R9. Write the justification of each property next to it.
2. Declare the arithmetic operators, negation, the comparisons, the IEEE equality, the conversions, the `Saturate` functions and the literal functions `Literal64` and `Literal32`.
3. Declare `System.Double`, `System.Single`, `System.Math` and `System.MathF` as modeled types, with the supported members as framework functions that read no mutable state, and add them to the framework manifest.
4. Measure the verification time on the test cases. Measured on 2026-11-25 with the model alone: Dafny verifies the model and the test cases in about 4 seconds, each literal included. A property of a product, such as `a * b >= a` for `a, b >= 1`, needs nonlinear arithmetic and is not proven without help. Two sources of cost are expected: the triggers of the quantified properties, since R5 quantifies over two values, which can cause many instantiations, and the nonlinear arithmetic on `real` produced by `x * y` and `x / y` when both operands are variables, which Z3 handles with a slower and less predictable procedure than linear arithmetic. R5 is stated at the operators (see [Rounding](#rounding)); the general form is added only if a test case needs it.

### Translation Library

5. Translate `float` and `double` in the [Types](../CAWD-TranslationLibrary-Specifications.md#types) section.
6. Translate the expressions that have a constant value to their exact value, from their bits.
7. Translate the binary and unary operators, the compound assignments, the increments and the decrements.
8. Translate the conversions, implicit and explicit, in both directions, with saturation for the casts in an `unchecked` expression.
9. Translate `==` and `!=` to the IEEE equality, and `Equals`, record equality and constant patterns to Dafny's `==`.
10. Translate the default values, `float?` and `double?`, and the use of both types as type arguments.
11. Report the unsupported operations. `UnsupportedCode.FloatingPoint` ([CAWD3002](../CAWD3002.md)) changes meaning: it is reported for an operation on `float` or `double` that is not supported, such as `%`, instead of for the types themselves. The members that the models don't declare are reported as excluded methods. Update its documentation page and its example, which currently suggests using integers instead.

### Specification

12. Replace the [Floating Point](../CAWD-TranslationLibrary-Specifications.md#floating-point) section of the Future Features with a section that specifies the translation of floating point, and update the Types, Expressions, Cast Expression, Constants, Records and Unsupported Feature Codes sections.
13. Specify the new declarations in the [framework specification](../CAWD-Framework-Specifications.md).

### Tests

14. Unit tests of the translation of each construct, as for the other features.
15. Verification tests, which run Dafny on translated code:
    + Code that must verify, for example a sum of non-negative values that is at least each of them, a method that checks `double.IsNaN` before comparing, or a value clamped with `Math.Min` and `Math.Max`.
    + Code that must not verify, for example `x + 1 > x`, `a + b == c` with variables set to 0.1, 0.2 and 0.3 (with constants, the comparison is the constant `false`), `x == x` without excluding NaN, and a division whose divisor may be zero.
16. Differential tests against .NET:
    + The tables of the special values, compared with the results of .NET for every combination of NaN, the infinities, zero, and nonzero finite values.
    + Properties R1 to R9, checked on the results of .NET for edge values (the overflow threshold and its neighbors, `MaxValue`, 2<sup>53</sup> and its neighbors, the subnormals and `Epsilon`) and for random values. The exact value of a `double` is obtained from its bits, as for the literals.
    + The conversions to integer types near the limits of each type, checked and saturated, and the conversion of NaN and the infinities.
    + `CompareTo`, `Math.Sign`, `Math.Round` on ties, and `IsNormal` and `IsSubnormal` around the thresholds.

## Decisions

The open questions of the first version of this proposal were decided on 2026-11-25:
+ Division by zero is a verification error, and negative zero is not part of the model (see [Division](#division)).
+ A conversion to an integer type is a verification error, except for a cast in an `unchecked` expression, which saturates as .NET does (see [Conversions](#conversions)).
+ R5 is stated at the operators, not as a quantified property, and the verification time is measured before any other change (see [Rounding](#rounding)).
+ `double.CompareTo`, `Math.Sign`, `Math.Round`, `double.IsNormal` and `double.IsSubnormal`, and their `float` counterparts, are part of the first version (see [Supported Members](#supported-members)).

The following points were decided on 2026-11-25, before the implementation:
+ `System.Double`, `System.Single`, `System.Math` and `System.MathF` are modeled types, so that the members that are not supported are excluded rather than generated without contract (see [Supported Members](#supported-members)).
+ R5 is a lemma with the `{:axiom}` attribute, called by the operators, whose postconditions Dafny proves (see [Rounding](#rounding)).
+ The types are named `float64` and `float32` in Dafny, as fixed names (see [Types](#types)).
+ The translation library goes to version 1.4.0. The framework builder has no version of its own: the framework is released with the translation library.
