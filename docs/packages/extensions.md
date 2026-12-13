# Verdict.Extensions

Multiple errors, combination and validation. Depends on `System.Memory` on
netstandard2.0 for `ArrayPool`.

This package allocates. That is the trade: the core is free because a failure
carries one error, and carrying several needs somewhere to put them.

## What is in it

| Type or method | Purpose |
|---|---|
| `MultiResult<T>` | a result whose failure carries several errors |
| `ErrorCollection` | the storage behind it |
| `Combine`, `CombineAll`, `Merge` | fold several results into one |
| `Ensure`, `EnsureAll`, `ValidateAll` | validation |
| `Try`, `TryResult` | turn an exception-throwing call into a result |

## Pooling, and when it applies

`ErrorCollection` uses `ArrayPool<Error>.Shared`, but only between
`ErrorCollection.PoolingThreshold` (8) and `ErrorCollection.PoolingCeiling`
(1024) errors.

| Size | Storage | Disposal |
|---|---|---|
| 8 or fewer | an exact array | nothing to dispose, `Dispose` is a no-op |
| 9 to 1024 | pooled | **read first, then call `DisposeErrors()`** |
| more than 1024 | an exact array | nothing to dispose |

Below the threshold the pool saved eight bytes when the caller got disposal right
and cost four hundred when they did not, and forgetting is the default outcome
for a struct that cannot be used with `using`. Above the ceiling a rented array
would sit on the large object heap and `ArrayPool.Shared` would keep it for the
life of the process. Neither band is pooled, so in both there is nothing to
dispose. Only the 9 to 1024 band rents, and only there does `DisposeErrors()`
do any work.

Nothing is dropped at any size. The bound is on what goes into the pool, not on
what you get back.

## If you are in the pooled band

```csharp
var result = Validate(request);          // more than eight errors
try
{
    return result.ToProblemDetails();    // read before releasing
}
finally
{
    result.DisposeErrors();
}
```

`ErrorCollection` is a struct, so `using` disposes a copy and not the original.
That is why the method is `DisposeErrors()` and not `Dispose()`.

A combinator such as `Map` or `Bind` gives the derived result its own storage
when the source was pooled, so disposing one cannot invalidate the other. Each
result owns what it holds, and you dispose the one you created.

Calling a combinator on a result whose errors you already released throws
`ObjectDisposedException`, which is the same rule as reading them. `ErrorsDisposed`
answers that without throwing, and anything rendering a failure can ask first.

## A result handed to `MultiResult<object>`

`MultiResult<object> outer = inner;` compiles for any result, by boxing. A
`Result`, `Result<T>`, `MultiResult` or `MultiResult<T>` is flattened, not wrapped
in a success: a failed one gives a failure with every error it held, and a
successful one gives a success holding its value. Pooled errors are copied, as
`Map` does, so each result owns its storage. A `RichResult` is in a package this
one has no reference to, and is found through `IBoxedResult` in the core
package: it is flattened too, and its metadata is dropped.

The other way round, a `MultiResult` handed to a `Result<object>` or a
`RichResult<object>` meets a result that holds one error. It gives a failure
with its first error, which is what `ToSingleResult()` gives, whether it holds
one error or several. `Try<object>` goes the same way, so a validation failure
with two errors is not reported as `UNHANDLED_EXCEPTION`.

Two inputs throw at the assignment to a `MultiResult<object>`, where 3.0.1
gave a success holding the boxed result:

| `inner` | Thrown | Why |
|---|---|---|
| `default(Result<T>)` | `InvalidOperationException` | the conversion reads `Error`, as `MultiResult<int> m = default(Result<int>);` always has |
| a `MultiResult` after `DisposeErrors()` | `ObjectDisposedException` | there is nothing left to copy, as in `Map` and `Bind` |

A default `RichResult` throws as the first row does. `Result<object>` and
`RichResult<object>` do not throw for the first row. They carry the invalid
failure through, and its `Error` throws when it is read. For the second row they
throw the same `ObjectDisposedException`.

`Result<T>.Failure("", "")` threw here in 3.1.0, because `Error` took it for a
default result. It is an ordinary failure now and converts like one.

## What it costs

| Operation | Bytes |
|---|---:|
| `MultiResult<T>.Success`, `Combine`, `Ensure`, `Try` with no throw | 0 |
| `MultiResult<T>.Failure(error)` | 48 |
| `ErrorCollection.Create` for three errors | 96 |
| `Try` on the catch path | 384, mostly the exception |
