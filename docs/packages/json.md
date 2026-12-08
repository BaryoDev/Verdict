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
| `error` given twice, or `code` or `message` given twice inside it | `JsonException` |
| an error code longer than 256 characters | `JsonException` |
| truncated or wrong-typed | `JsonException` |

A success with no `value` property used to become a success carrying
`default(T)`. For `Result<Uri>` that is a success carrying null, produced from a
truncated request body, and the null then travelled instead of being rejected at
the edge. The whole contract of the type is that a success has a value.

A payload that says two things is rejected, not resolved. `isSuccess` used to
take the last value given, and a success dropped any `error` beside it, so a
reader that takes the first `isSuccess`, or that treats a present `error` as a
failure, saw a different result in the same bytes. A repeated `error`, and a
repeated `code` or `message` inside an error, also took the last one and are
rejected the same way, for a result and for an `Error` read on its own.
Property names are matched without regard to case, so `isSuccess` and
`IsSuccess` in one payload count as a repeat. Two cases are left as they were:
a repeated `value` takes the last one, and a failure that also carries a
`value` stays a failure.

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

System.Text.Json uses the first converter in `options.Converters` that fits a
type, so the order of registration decides three things:

- **Register your own `JsonConverter<Error>` before any Verdict helper.** One
  added after a helper is never used, for an `Error` on its own or as a
  property, on write or on read. `AddVerdictResultConverter()` registered no
  `Error` converter before, so a converter added after it used to run and no
  longer does.
- **Call `AddVerdictConverters(includeExceptionDetails: true)` before the other
  helpers.** Called after `AddVerdictConverter<T>()` or
  `AddVerdictResultConverter()`, it does not add exception details to an
  `Error` on its own, or to the result types those helpers registered.
- **An `Error` property on another type is written as lower case `code` and
  `message`**, whatever the naming policy, because the converter writes those
  names itself. After `AddVerdictResultConverter()` alone it used to be written
  by the object serialiser as `Code`, `Message` and `Exception`.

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
`Exception.TargetSite` and produced two. On net8.0 and later the property is
`[JsonIgnore]` now, so the generator skips it and an existing suppression for
those two can go. A net6.0 or net7.0 consumer gets the netstandard2.0 build,
which does not carry the attribute, so its generated context still emits the
serializer and still needs the suppression.
