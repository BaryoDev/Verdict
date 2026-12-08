# Verdict.Json

`System.Text.Json` converters for `Result<T>`, `Result` and `Error`.

```csharp
var options = VerdictJsonExtensions.CreateVerdictJsonOptions();
var json = JsonSerializer.Serialize(Result<int>.Success(42), options);
// {"isSuccess":true,"value":42}
```

## Reading untrusted input

This is the one package that reads bytes your process did not write, so it is
strict about what it accepts.

| Payload | Result |
|---|---|
| `{"isSuccess":true,"value":42}` | success carrying 42 |
| `{"isSuccess":true,"value":null}` | success carrying null, because the payload said so |
| `{"isSuccess":true}` | **`JsonException`** |
| `{"isSuccess":false}` | `JsonException`, no error supplied |
| `{"value":42}` | `JsonException`, no `isSuccess` |
| `{"isSuccess":true,"value":42,"error":{...}}` | `JsonException`, a success cannot carry an error |
| `isSuccess` given twice | `JsonException`, whatever the two values are |
| an error code longer than 256 characters | `JsonException` |
| truncated or wrong-typed | `JsonException` |

A success with no `value` property used to become a success carrying
`default(T)`. For `Result<Uri>` that is a success carrying null, produced from a
truncated request body, and the null then travelled instead of being rejected at
the edge. The whole contract of the type is that a success has a value.

A payload that says two things is rejected, not resolved. `isSuccess` used to
take the last value given, and a success dropped any `error` beside it, so a
reader that takes the first `isSuccess`, or that treats a present `error` as a
failure, saw a different result in the same bytes. Property names are matched
without regard to case, so `isSuccess` and `IsSuccess` in one payload count as
a repeat. Two cases are left as they were: a repeated `value` takes the last
one, and a failure that also carries a `value` stays a failure.

A code set in source can be any length. One read from JSON is limited to 256
characters, because it goes into every log line and problem document built
from the error. A failure whose code is longer than that still serialises, and
is rejected when read back.

## What is written

The converters write the code and the message of an `Error`, and nothing from
`Error.Exception` unless `includeExceptionDetails` is passed as true, which
adds the exception's type name and message.

Every registration helper (`AddVerdictConverters`, `AddVerdictConverter<T>`,
`AddVerdictResultConverter`) registers the `Error` converter, so an `Error`
serialised on its own or as a property of another type goes through it too.

With no Verdict converter registered at all, as in
`Results.BadRequest(result.Error)`, System.Text.Json writes `Code` and
`Message` and skips `Exception`, because the property is marked `[JsonIgnore]`
on the net8.0 and net10.0 builds. The netstandard2.0 build of the core package
has no dependencies and cannot carry the attribute. There, an `Error` given to
System.Text.Json without a Verdict converter is written with its exception, so
register one.

## Native AOT

The convenience factory uses `MakeGenericType`, so it is annotated
`[RequiresDynamicCode]`. Under AOT, register the closed generic and serialise
through a `JsonTypeInfo` rather than through the options:

```csharp
[JsonSourceGenerationOptions(Converters = new[] { typeof(ResultJsonConverter<int>) })]
[JsonSerializable(typeof(Result<int>))]
internal partial class AppJsonContext : JsonSerializerContext { }

var json = JsonSerializer.Serialize(result, AppJsonContext.Default.ResultInt32);
```

The `JsonSerializer.Serialize(value, options)` overload carries
`RequiresDynamicCode` whatever converters are registered on the options, so it
warns under AOT even when everything it needs is source-generated. Use the
`JsonTypeInfo` overload and it does not.

`tests/Verdict.Aot.Smoke` is exactly this, published and run by CI. It
publishes with no IL2026 warning. A consumer's source-generated context used
to emit an `Exception` serializer for `Error.Exception`, which touched
`Exception.TargetSite` and produced two. The property is `[JsonIgnore]` now, so
the generator skips it and an existing suppression for those two can go.
