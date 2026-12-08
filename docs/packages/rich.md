# Verdict.Rich

Success messages and error metadata carried on the result itself.

```csharp
RichResult<Order> result = Load(id)
    .WithSuccess("loaded from cache")
    .WithErrorMetadata("orderId", id);

foreach (var success in result.Successes) { /* ... */ }
```

Metadata lives inside the struct, in an `ImmutableList` and an
`ImmutableDictionary`. Before 2.0 it lived in thread-local storage keyed by the
result, which leaked.

## What it costs

| Operation | Bytes |
|---|---:|
| `AsRich()` | 0 |
| `WithSuccess` | 80, one immutable list node |
| `WithErrorMetadata` | 104, one immutable dictionary node |

Attaching metadata allocates. That is what an opt-in package is for: the core
stays free and you pay only where you asked for something extra.

## Breaking change from 2.0

`WithSuccess()` and `WithErrorMetadata()` return `RichResult<T>`, not
`Result<T>`. `Successes` and `ErrorMetadata` are properties, not methods.
Implicit conversions run in both directions, and converting back to `Result<T>`
drops the metadata.

## A result handed to `RichResult<object>`

`RichResult<object> outer = inner;` compiles for any result, by boxing. A
`Result`, `Result<T>`, `RichResult` or `RichResult<T>` is flattened, not wrapped
in a success: a failed one gives a failure with the same error, a successful one
gives a success holding its value, and a rich result keeps its success messages
and error metadata. A `MultiResult` is in a package this one has no reference
to, and is found through `IBoxedResult` in the core package: with one error it
gives a failure with that error, and with several it throws `ArgumentException`,
because a `RichResult<object>` holds one. Call `ToSingleResult()` first.

A `RichResult` handed to a plain `Result<object>` or to a `MultiResult<object>`
is flattened as well. Its success messages and error metadata are dropped
there, as they are in the conversion to `Result<T>`, and `AsRich()` on that
`Result<object>` does not bring them back.
