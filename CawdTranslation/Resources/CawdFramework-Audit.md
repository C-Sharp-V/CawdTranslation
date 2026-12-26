# CAWD Framework Audit

Reference pack: 10.0.14
Contract catalog: 4.0.5
Audited types: 3487
Accepted types: 599
Flagged types: 0

## Collections (0)

None.

## Derivable Classes (0)

None.

## Readonly Structures (0)

None.

## Ref Structs (0)

None.

## Accepted Types Not Flagged (0)

None.

## Conditions Not Translated (5)

- `` M:System.AggregateException.#ctor(System.Exception[]) ``: `` !System.Linq.Enumerable.Contains(innerExceptions, null) `` (CAWD5030: The LINQ call System.Linq.Enumerable.Contains(innerExceptions, null) is not written in its reduced form.)
- `` M:System.AggregateException.#ctor(System.String,System.Exception[]) ``: `` !System.Linq.Enumerable.Contains(innerExceptions, null) `` (CAWD5030: The LINQ call System.Linq.Enumerable.Contains(innerExceptions, null) is not written in its reduced form.)
- `` M:System.IO.Stream.ReadAtLeast(System.Span{System.Byte},System.Int32,System.Boolean) ``: `` minimumBytes >= 0 && minimumBytes <= buffer.Length `` (System.Span<byte>.Length.get has a precondition)
- `` M:System.Threading.Lock.TryEnter(System.TimeSpan) ``: `` (long)timeout.TotalMilliseconds >= -1 && (long)timeout.TotalMilliseconds <= int.MaxValue `` (a conversion can overflow)
- `` M:System.Type.MakeGenericType(System.Type[]) ``: `` typeArguments is not null && !System.Linq.Enumerable.Contains(typeArguments, null) `` (CAWD5030: The LINQ call System.Linq.Enumerable.Contains(typeArguments, null) is not written in its reduced form.)
