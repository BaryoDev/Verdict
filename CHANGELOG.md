# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [3.2.0] - 2026-12-13

### Fixed

- **`Result<T>.Failure("", "")` was accepted and then threw on every read.**
  `Error` took a failure with an empty code and an empty message for
  `default(Result<T>)`, so `Error`, `Map`, `Bind`, `Match`, `ToJson` and
  `ToHttpResult` all threw `InvalidOperationException` with "invalid state
  (likely from default struct initialization)", far from the call that built
  it. The same went for `Result.Failure("", "")` and for an `Error` built from
  nulls. `Error` now tells the two apart: a default result holds
  `default(Error)`, whose `Code` is null, and an `Error` that was constructed
  never has a null `Code`. A failure with an empty code and message reads as
  what it is, an error with an empty code and an empty message.
  `default(Result<T>)`, `default(Result)` and `Failure(default(Error))` still
  throw when `Error` is read.

  What changes for existing code: an assignment of `Result<T>.Failure("", "")`
  to a `MultiResult<T>` or `MultiResult<object>` threw
  `InvalidOperationException` in 3.1.0 and now gives a failure with that one
  error. Code that caught the exception to detect an empty failure should test
  `error.Code.Length == 0 && error.Message.Length == 0`. `ToJson` writes such a
  failure as `{"isSuccess":false,"error":{"code":"","message":""}}`, and
  `FromJson` reads it back as the same failure. An `error` that is missing, null
  or an object without `code` and `message` is still refused.
- **A success mapped to 205 wrote a body.** `ToHttpResult(successStatusCode: 205)`
  returned a JSON result and `ToActionResult(successStatusCode: 205)` an
  `ObjectResult`, and Kestrel does not allow a body on 205. On .NET 8 it threw
  after the handler returned and logged an unhandled exception. On .NET 10 the
  response went out with a `Content-Type` and no length, and the client waited
  for a body until its own timeout. 205 is now handled like 204 and 304: a bare
  status code, on every `ToHttpResult` and `ToActionResult` overload. If you
  returned a value with 205, the value is no longer written. Use 200.
- **An `UNHANDLED_EXCEPTION` error answered 400 once its exception was gone.**
  `ErrorStatusCodeMapper` returned 500 for it only while `Error.Exception` was
  set. `Verdict.Json` never writes the exception, so a service that read the
  error back from another service and called `ToHttpResult` answered 400 with
  `"errorCode":"UNHANDLED_EXCEPTION"`, and the failure stayed out of 5xx
  alerting. `Error.UnhandledExceptionCode` now has a default mapping to 500. A
  mapping of your own for that code, in `options.StatusCodeMappings` or through
  `RegisterMapping`, still wins.
- **`LogStructured` logged a failure at Information.** It had one delegate,
  fixed at that level, so a failure and its exception fell below a Warning
  filter while `Log` and `LogError` put the same result at Error. A failure is
  now logged at Error. A success stays at Information, and the event id (3,
  `ResultStructured`), the template and the properties are the same. If an
  alert counts Error entries, failures passed to `LogStructured` now count.
  The `messageTemplate` argument is not a template and never was: it is logged
  as text, so `{OrderId}` in it is printed as is. Its doc comment and
  docs/packages/logging.md now say so. The docs said `LogStructured` took
  "your own event and property names", which it does not.
- **`WithTimeout` left the operation unobserved when the caller cancelled.**
  2.6.0 observed the abandoned task on the timeout exit only. When the caller's
  token was cancelled, during the wait or before the call, `WithTimeout` threw
  `OperationCanceledException` and a fault that arrived later in the operation
  was raised through `TaskScheduler.UnobservedTaskException`. The task is now
  observed on every exit that stops waiting for it. `WithTimeout` still throws
  `OperationCanceledException` for a cancelled token, and the operation's own
  exception is still not rethrown to a caller that cancelled.

## [3.1.0] - 2026-12-08

A failed result assigned to `Result<object>` no longer reads as a success,
`Verdict.Json` stops writing exceptions and accepting contradictory payloads,
and `Verdict.AspNetCore` is trim and Native AOT safe. Each fix has a test that
fails without it. All eight packages are 3.1.0.

### Added

- `ToHttpResult` overloads that take a `JsonTypeInfo<T>` (generic, with and
  without an `HttpContext`) or a `JsonTypeInfo<ProblemDetails>` (non-generic).
  They are trim and Native AOT safe. ([#61](https://github.com/BaryoDev/Verdict/issues/61))
- `IBoxedResult`, a public interface in the core package. `Result`, `Result<T>`,
  `RichResult`, `RichResult<T>`, `MultiResult` and `MultiResult<T>` implement
  it, and `Result<object>`, `RichResult<object>` and `MultiResult<object>` test
  a boxed value for it. That is how a package flattens a result type from a
  package it has no reference to (see Fixed). It has three members, implemented
  explicitly on the structs: `Succeeded`, `BoxedValue` and `RawError`. It is
  for the Verdict packages. Implementing it in your own code is not supported,
  and it is marked `EditorBrowsable(Never)`. This adds to the public API of
  Verdict, Verdict.Rich and Verdict.Extensions and removes nothing, so it is a
  minor version.

### Changed

- `Verdict.AspNetCore` is now `IsTrimmable` and `IsAotCompatible`. Every existing
  `ToHttpResult` overload keeps its signature and its output, and is now marked
  `RequiresUnreferencedCode` and `RequiresDynamicCode`. An app that is trimmed or
  published with Native AOT, and builds with warnings as errors, will fail to
  build after upgrading until it switches to a `JsonTypeInfo` overload. To
  migrate, pass a generated type (`result.ToHttpResult(AppJson.Default.Order)`).
  Suppressing IL2026 and IL3050 is not a fix for a trimmed app: `PublishTrimmed`
  turns reflection-based serialisation off by default, so the old overload can
  throw at run time. A `#pragma` also does not reach the publish-time trimmer;
  if you suppress, use `UnconditionalSuppressMessage` and only in an app that is
  not trimmed.
- **A successful result assigned to `Result<object>`, `RichResult<object>` or
  `MultiResult<object>` now carries the inner value, not the boxed result.**
  This is the other half of the fix below, and it changes what working code
  reads. No signature changed. A `Result.Success()` assigned to `Result<object>`
  is a success holding `null`. To keep a result inside a result on purpose, name
  it in the type: `Result<Result<int>>` is not flattened. What a caller can see:

  1. A cast to the result type throws. Cast to the value type.

     ```csharp
     Result<object> outer = Result<int>.Success(42);

     var old = ((Result<int>)outer.Value).Value;   // 3.0.1: 42. Now: InvalidCastException
     var now = (int)outer.Value;                   // 42
     ```

  2. A type test stops matching and throws nothing. `outer.Value is Result<int> r`,
     `as` and a `switch` on the type now take the other branch. Test the outer
     result and read the value: `outer.IsSuccess && outer.Value is int n`.
  3. The JSON changes shape. `ToJson` wrote
     `{"isSuccess":true,"value":{"isSuccess":true,"value":42}}` and now writes
     `{"isSuccess":true,"value":42}`. An endpoint that returns the
     `Result<object>` through `ToHttpResult`, with the Verdict.Json converters
     registered on the HTTP JSON options, answered `{"isSuccess":true,"value":42}`
     and now answers `42`. For a `Result.Success()` it answered
     `{"isSuccess":true}` and now answers 200 with an empty body. A client that
     read `value` out of that body reads the body itself. Without the converters
     on the HTTP JSON options those endpoints answered 500 and now answer the
     same `42` and empty body.
  4. Some assignments throw where 3.0.1 gave a success holding the boxed
     result. `MultiResult<object> outer = inner;` throws
     `InvalidOperationException` for `default(Result<T>)`,
     `Result<T>.Failure("", "")` and a default `RichResult`, as the same
     assignment to a `MultiResult<T>` of any other `T` always has.
     `Result<object>` and `RichResult<object>` do not throw for those. They
     carry the invalid failure through, and its `Error` throws when it is read.
     A `MultiResult` whose pooled errors were already released throws
     `ObjectDisposedException` in all three, as `Map` and `Bind` do. Convert
     before calling `DisposeErrors()`, and build failures with a code or a
     message.
- On net8.0 and later, a source-generated `JsonSerializerContext` that includes
  a Verdict type no longer emits an `Exception` serializer, so the two IL2026
  warnings for `Exception.TargetSite` are gone and a suppression added for them
  can be removed. A net6.0 or net7.0 consumer gets the netstandard2.0 build and
  still sees them. CI now fails on the first IL2026 in the Native AOT publish,
  where it used to allow two.

### Fixed

- **`ErrorJsonConverter` accepted an error code with a carriage return or line
  feed.** The code went on into log lines as `[{ErrorCode}]` and could forge a
  line. It now throws `JsonException` for a code containing a control character.
  The comment on `Error` that claimed the code throws on bad input is corrected.
- **A failed result assigned to `Result<object>` became a success.**
  `Result<object> outer = inner;` compiles for any `Result<T>` or `Result`,
  because the compiler boxes `inner` and uses the conversion from `T`. The
  outcome was a success holding the boxed failure, so an endpoint typed
  `Result<object>` that returned a failed lookup took the success path. With the
  Verdict.Json converters registered on the HTTP JSON options it answered 200
  with the failure as the body. With the stock options the boxed result could
  not be serialised and the request ended in a 500, for a successful inner
  result as well. The same happened with `Result<object>.Success(inner)`, with
  `RichResult<object>` and `MultiResult<object>`, and with `Map` or `Try`
  producing `object`. The result is now flattened: a failed one gives a failure
  with the same error, a `MultiResult` handed to `MultiResult<object>` keeps
  every error and a `RichResult` handed to `RichResult<object>` keeps its
  metadata. Only `T = object` pays: one type test for a class instance and two
  for a boxed value type, in `Result<object>` and in `MultiResult<object>`, and
  twice that in `RichResult<object>`, which builds a `Result<object>`. Every
  other `T` the JIT knows pays nothing, and shared generic code pays one type
  compare (two for `RichResult<T>`, which builds a `Result<T>`).
- **The same across packages.** A `RichResult` or `MultiResult` assigned to a
  plain `Result<object>`, a `MultiResult` assigned to `RichResult<object>` and a
  `RichResult` assigned to `MultiResult<object>` became a success too, and the
  target package could not name the source type to stop it. They are flattened
  through the new `IBoxedResult` (see Added). What the target cannot hold is
  dropped. A `RichResult` loses its success messages and error metadata outside
  a `RichResult<object>`, as it does in its conversion to `Result<T>`. A failed
  `MultiResult` gives a failure with its first error outside a
  `MultiResult<object>`, as `ToSingleResult()` does, whether it holds one error
  or several, so `Try<object>` and an endpoint typed `Result<object>` get the
  failure and never an exception for it. Assign it to a `MultiResult<object>`
  to keep every error. Verdict, Verdict.Rich and Verdict.Extensions all need to
  be on this version: a 3.0.1 Verdict.Rich or Verdict.Extensions next to the
  new core is still wrapped.
- **An `Error` serialised without the Verdict `Error` converter wrote its
  exception.** `AddVerdictResultConverter()` registered no `Error` converter,
  and an `Error` given to System.Text.Json with no Verdict options at all, as in
  `Results.BadRequest(result.Error)`, never had one. For an exception that was
  built and never thrown, the output carried the original message that
  `FromException(ex, sanitize: true)` was meant to hide. For a thrown one,
  serialisation failed on `TargetSite` with `NotSupportedException`, so a 400
  became a 500. `AddVerdictResultConverter()` now registers the `Error`
  converter like the other helpers, and `Error.Exception` is marked
  `[JsonIgnore]` on the net8.0 and net10.0 builds. The netstandard2.0 build of
  `Verdict` has no dependencies and cannot carry the attribute, so there a bare
  `Error` still needs a Verdict converter registered. If you relied on
  System.Text.Json writing `Exception` for a bare `Error`, read
  `error.Exception` and write the parts you want yourself.

  Code that calls `AddVerdictResultConverter()` sees four changes, all because
  System.Text.Json uses the first converter registered for a type:
  - A `JsonConverter<Error>` of your own added after it is no longer used, on
    write or on read. Register your own `Error` converter before any Verdict
    helper.
  - `AddVerdictConverters(includeExceptionDetails: true)` called after it no
    longer adds exception details to a bare `Error`. Call `AddVerdictConverters`
    first.
  - An `Error` property on another type is written as lower case `code` and
    `message`, whatever the naming policy. It was `Code`, `Message` and
    `Exception`.
  - A bare `Error` is read through the converter, where it used to come back as
    `default(Error)`.
- **`ErrorJsonConverter` accepted an error code of any length.** The message is
  cut to 4,096 characters, but a 5,000,000 character code was kept whole and
  went into every log line and problem document built from the error. A code
  longer than 256 characters now throws `JsonException`, and one over 1,536
  bytes of JSON text is refused before it is decoded. A code set in source is
  not limited, so a failure whose code is longer than 256 characters still
  serialises and is rejected when read back. To migrate, shorten the code.
- **A payload that said both success and error was read as a success**, and a
  repeated `isSuccess` took the last value. `{"isSuccess":true,"value":1,"error":{...}}`,
  `{"isSuccess":false,"error":{...},"isSuccess":true,"value":7}` and the
  non-generic `{"isSuccess":true,"error":{...}}` all returned a success with the
  error dropped. Each now throws `JsonException`, in `ResultJsonConverter<T>` and
  `ResultNonGenericJsonConverter`. A repeated `error`, and a repeated `code` or
  `message` inside an error, also took the last one and now throw too,
  including for an `Error` read on its own. A repeated `value` still takes the
  last one, and a failure that also carries a `value` is still a failure.
  Nothing Verdict has written since `Verdict.Json` first shipped in 2.2.0 is
  affected. To migrate, a producer that writes an `error` object beside a
  success has to leave it out, and one that writes `isSuccess`, `error`, `code`
  or `message` twice has to write it once.

### Documentation

- The README no longer says every operation allocates nothing. It says the 46
  operations in the gate do, and that 15 more have a byte budget. The count in
  the design notes is corrected from 41 to 46.
- `TryExtensions` documents that an `OperationCanceledException` thrown by the
  action becomes an `UNHANDLED_EXCEPTION` failure rather than propagating.

## [3.0.1] - 2026-09-29

Fixes from an audit of 3.0.0. Each one has a test that fails on 3.0.0.

### Fixed

- **A `MultiResult` failure leaked exception messages into the response.** The
  multi-error path wrote `[CODE] message` for every error and ignored
  `IncludeErrorMessage`, `IncludeErrorCode` and `IncludeExceptionDetails`. It now
  applies them the same way the single-error path does, and a new
  `CreateFromMultiResult(result, options)` overload takes options directly. This
  predates 3.0.0.
- **A success mapped to 204 or 304 no longer writes a body.** `ToHttpResult` and
  `ToActionResult` serialised the value anyway, and Kestrel throws when a
  response with those codes has a body.
- **The `ValueTask` fast path no longer throws out of the call.** When the source
  had already completed, an exception from the delegate escaped synchronously,
  while the pending path put it in the task. Both now fault the task. An
  already cancelled token gives a canceled task instead of a synchronous throw.
- **Message neutralising missed C1 controls, NEL, U+2028 and U+2029**, which
  some log viewers and JavaScript treat as line breaks.
- **Truncation could split a surrogate pair**, leaving a lone high surrogate that
  an encoder rejects or turns into U+FFFD.
- **`ErrorStatusCodeMapper.GetStatusCode(default)` threw** on the null code. It
  now returns 400, or 500 when an exception is attached.
- **Reading `Value` on a failed `MultiResult` after `DisposeErrors`** threw
  `ObjectDisposedException` instead of the documented
  `InvalidOperationException`.
- `ResultLogger` awaits with `ConfigureAwait(false)`.

### Changed

- **`MultiResult.Failure` with no errors now throws `ArgumentException`.** It
  used to build a failure that reported nothing and rendered as an empty 400.
- **A `MultiResult` that holds an error with an exception now maps to 500**,
  matching the single-error path, rather than 400.

## [3.0.0] - 2026-08-31

The release where the zero-allocation claim became something the build enforces
rather than something the README asserts, and where the defaults that leak stopped
leaking.

### Breaking

- **`Error.FromException` no longer sets `Code` to the exception's type name.** It
  uses `Error.UnhandledExceptionCode`. The type name identifies the data access
  stack and often the vendor, and it reached clients through the ProblemDetails
  `errorCode` extension, which is on by default, while the option that exists to
  hide exception detail is off by default. The type is still on
  `error.Exception`. (#46)
- **`Error.ToString()` no longer renders the exception.** It prints
  `[CODE] message`, with the exception's type name appended when one is attached.
  The generated record-struct `ToString` printed every property, so a sanitised
  error handed the original message back the moment anything logged it, and cost
  1,544 bytes doing it. (#19)
- **Error messages are neutralised and bounded at construction.** Control
  characters become spaces, and anything past `Error.MaxMessageLength` (4096) is
  truncated with `Error.TruncationMarker`. A clean message is returned by
  reference, so the hot path still allocates nothing. (#47, #48)
- **`IncludeErrorMessage = false` now suppresses at any status code**, not only
  5xx, and an error carrying an exception has both its message and its code
  withheld unless `IncludeExceptionDetails` is on. (#45, #46)
- **An error carrying an exception maps to 500** rather than 400 when nothing
  else claims its code. Server failures used to leave as client errors and never
  reach 5xx alerting. (#45)
- **`VerdictProblemDetailsOptions.GenericServerErrorMessage` is renamed
  `GenericErrorMessage`.** The old name still works and forwards. (#45)
- **A JSON success carrying no `value` property is rejected** instead of becoming
  a success holding `default(T)`. An explicit `"value":null` is still accepted.
  (#27)
- **A `MultiResult` derived from another owns its own errors.** Combinators used
  to pass the collection through, so disposing either broke the other. A
  combinator called on a result whose errors were already released now throws
  `ObjectDisposedException` rather than quietly producing a broken result. (#28)
- **MVC `ActionResult` responses now carry `application/problem+json`.** The
  minimal API paths always did, so the same error reached a client differently
  depending on which conversion produced it.

See [docs/migration-2.x-to-3.0.md](docs/migration-2.x-to-3.0.md). Two of these
need an edit; the rest do not.

### Added

- **`net10.0` alongside `netstandard2.0` and `net8.0` on every package.** Purely
  additive, same as the net8.0 addition in 2.8.0: no consumer moves, and .NET 10
  consumers stop resolving the net8.0 assets. All eight packages now ship
  `lib/net10.0`. `Verdict.AspNetCore` targets net8.0 and net10.0 only.
- **The trimming and AOT properties now apply to every .NET target.** They were
  matched on `'$(TargetFramework)' == 'net8.0'`, which is evaluated before that
  property is set, so only the per-TFM inner build of a multi-targeting project
  ever matched. `Verdict.AspNetCore` was single-target and silently had no
  `IsTrimmable`, no `IsAotCompatible` and no trim analyser. It is now marked
  explicitly not trim safe, because six `Results.Json(T)` call sites serialise an
  arbitrary `T` reflectively. Tracked in #61.

- **`ValueTask` overloads throughout `Verdict.Async`,** with a synchronous fast
  path when the antecedent has already completed. A four-step chain over
  completed antecedents goes from 480 bytes to 0. A `ValueTask` may be awaited
  only once; `AsTask()` and `AsValueTask()` bridge the two. (#32, #42)
- **`MatchAsync` on both async APIs.** A pipeline previously had to be awaited
  into a local and matched in synchronous code. (#43)
- **`ToHttpResult` and `ToActionResult` overloads taking an `HttpContext`,** which
  resolve the configuration registered by `AddVerdictProblemDetails`. The
  interfaces were registered in 2.7.0 and nothing ever resolved them. (#26)
- **`MultiResult.ErrorsDisposed` and `ErrorCollection.Detach`.** (#28)
- **`tests/Verdict.Allocation.Tests`**, covering every package: 41 operations
  that must allocate nothing, 15 with a named byte budget, and sustained
  concurrent use asserting no collection at any generation. (#25, #52)
- **`tests/Verdict.Aot.Smoke`**, a `PublishAot` console app that CI publishes and
  runs on every push. (#29)
- **`tests/Verdict.NetStandard.Tests`**, which loads the netstandard2.0 assets
  that shipped untested for eight releases. (#30)
- **`tests/Verdict.Docs.Tests`**, which checks the claims the documentation makes.
  (#54)
- **Secure-defaults and untrusted-payload tests**, asserting what a
  default-configured pipeline does rather than what it can be configured to do.
  (#53)
- **Eight package guides** under `docs/packages/`, which the docs index had
  linked to since before they existed, and `docs/design-decisions.md`. (#31, #57)

### Fixed

- **`LogError` and the custom-level `Log` dropped `Error.Exception`,** so the
  stack trace never reached the sink. `ResultLogger` always passed it. (#20)
- **`MultiResult.ToString()` threw after `DisposeErrors()`.** (#21)
- **`ErrorCollection` pooled where pooling lost.** It now pools only between 8 and
  1024 errors: below that the disposal contract cost more than the pool saved,
  above it `ArrayPool.Shared` retained a large object heap array for the life of
  the process. Forgetting to dispose went from 496 bytes an operation to 96.
  Nothing is dropped at any size. (#44, #48)
- **`Microsoft.SourceLink.GitHub` bumped to 10.0.401** for CVE-2026-62900
  (GHSA-23fw-v26w-5fgq), which flagged the `Microsoft.Build.Tasks.Git` 8.0.0 it
  pulled in. Restore failed for every project, so nothing compiled. The
  `System.Memory` floor on the netstandard2.0 backfill moves 4.5.5 to 4.6.3 with
  it, because the new SourceLink pulls `System.IO.Hashing`, which requires it.
- **A publish could ship any branch to NuGet.** The tag check was guarded by the
  ref being a tag while the push was guarded only by `dry_run`, so a manual
  dispatch with `dry_run=false` skipped it. (#41)
- **`ProblemDetailsFactory.CreateFromMultiResult` threw on a released
  collection,** from inside the code building the error response. (#49)
- **The benchmark runner discarded its arguments,** so the scheduled workflow's
  `--filter` and `--exporters` did nothing and the JSON benchmarks never ran.
  (#22)

### Changed

- **The suite runs on .NET 10 as well as .NET 8.** Every test project targets
  both, and CI fails if the two counts do not match. A matrix leg with
  `DOTNET_ROLL_FORWARD` was tried first and did nothing: the hosted image ships
  .NET 8, 9 and 10, roll-forward never engages when an exact match is present, so
  both legs ran the net8.0 assets on .NET 8. (#38)
- **Coverage has a floor.** The nine Cobertura reports are merged first, because
  each lists every package and a naive sum lands nowhere near the truth. Measured
  76%, not the 98.4% the badge claimed. (#40)
- **Dependency advisories fail the build**, at any severity, including transitive
  packages. (#51)
- **The examples project is in the solution**, so CI compiles it. (#39)
- **All eight packages carry an icon.** (#56)
- **Benchmarks measure ErrorOr and CSharpFunctionalExtensions**, not only
  FluentResults. All four allocate nothing on the success path, so that is table
  stakes rather than a differentiator. (#58)
- **README rewritten**, 546 lines to 252. It recommended
  `FromException(ex, sanitize: true)` as the way to avoid leaking details, which
  this release had to fix; it claimed 525 tests against a suite of 601; and it
  omitted the sustained-load result, which is the best evidence the project has.
  (#23, #55, #59)
- **SECURITY.md** lists the supported versions and states the trust boundary.
  (#50)

## [2.8.0] - 2026-08-18

### Fixed

- **`ErrorCollection.Create` leaked its pooled buffer when enumeration threw.**
  The `ICollection<Error>` fast path rented from `ArrayPool<Error>.Shared` with
  no `try`/`catch`, so a throwing enumerator lost the buffer until GC collected
  it, defeating the pooling the type exists for. It now returns the buffer on
  the exception path, and uses the number of items actually yielded rather than
  `Count`, so a collection whose `Count` overstates its enumeration no longer
  exposes stale pooled slots. Thanks to @snowyukitty. (#24, #34)
- **`ProblemDetailsFactory`'s process-wide defaults leaked between tests.** Four
  test classes shared that static while xUnit ran them in parallel, so a class
  mutating it could run alongside the class reading it. The suite was
  order-dependent rather than flaky: it passed on an incremental build and
  failed after a clean one. (#33, #36)

### Added

- **`net8.0` alongside `netstandard2.0` on every package.** Purely additive:
  existing consumers resolve exactly as before, and .NET 8 consumers now get a
  target the trimming and AOT analyzers can actually see, so a trim warning
  surfaces at build time rather than as a missing method at run time.
- **The zero-allocation promise is now enforced by a test, not asserted in the
  README.** `AllocationTests` measures allocations directly on the success path.
  Until now a contributor could break the reason to use this library without
  breaking a single behavioural test: add a field that boxes, capture a variable
  in a lambda, return an interface instead of the struct, and everything still
  went green while the benchmark quietly regressed.
- **The public API surface of all eight packages is pinned.** Any change to a
  signature, an accessibility, a base type or a default parameter now fails a
  test with a readable diff, and the failure message states the versioning rule
  it implies.

### Changed

- No public API was added, removed or altered in this release; the approval
  snapshots are unchanged from 2.7.0.

## [2.7.0] - 2026-08-07

### Fixed

- **`AddVerdictProblemDetails` registered nothing in the container.** It took an
  `IServiceCollection`, assigned a process-wide static, and returned the
  collection untouched. Two applications hosted in one process therefore shared
  a single configuration and the last registration won. Options and services are
  now registered properly and scoped to the container.

### Added

- `IVerdictProblemDetailsFactory` and `IErrorStatusCodeMapper`, both registered
  by `AddVerdictProblemDetails`, so ProblemDetails generation and status code
  mapping read the options of the container they are resolved from.
- `VerdictProblemDetailsOptions.StatusCodeMappings` for per-container error code
  to status code mappings, checked before the shared defaults. Prefer this to
  the process-wide `ErrorStatusCodeMapper.RegisterMapping`.
- `ProblemDetailsFactory.ResetDefaultOptions()` so tests can restore the
  process-wide default instead of leaking configuration into later tests.

### Notes

The static path is unchanged and still supported. `ToActionResult` and
`ToHttpResult` are extension methods with no access to DI, so they continue to
read the process-wide defaults, which `AddVerdictProblemDetails` still assigns.
For a single application both paths agree.

## [2.6.0] - 2026-08-07

### Added

- **Combinators for `MultiResult`.** Accumulating validation errors previously
  ended the chain: `MultiResult<T>` had no `Map`, `Bind` or `Match`, so the
  moment you used `EnsureAll` you dropped off the composable API. Adds `Map`,
  `Bind`, `Match`, `OnSuccess`, `OnFailure` and the async forms `MapAsync`,
  `BindAsync` and `OnSuccessAsync`, for both the generic and non-generic types.
  A failure carries its `ErrorCollection` through unchanged rather than copying
  it, so pooled buffers are neither duplicated nor orphaned, and the failure
  branch of `Match` and `OnFailure` receives that collection by value so nothing
  allocates.

### Changed

- Publishing now uses **NuGet Trusted Publishing**. The workflow exchanges a
  short-lived GitHub OIDC token for a NuGet key valid for one hour, so no
  long-lived API key is stored in the repository.


### Fixed

- **`WithTimeout` did not time out when given a `CancellationToken`.** The
  overload created a linked `CancellationTokenSource` and called `CancelAfter`,
  but never passed the token to anything. The awaited task was created by the
  caller and had no knowledge of it, so the timeout had no effect and the call
  waited for the operation to finish. All four overloads now share one race
  implementation.
- **Caller cancellation was reported as a timeout.** Cancelling the supplied
  token produced a timeout `Error` instead of an `OperationCanceledException`,
  so callers could not tell "I cancelled this" from "the service was slow".
- **A timed-out operation could surface as an unobserved task exception.** The
  abandoned task is now observed.
- `WithTimeout` validates its arguments: `ArgumentNullException` for a null
  task, `ArgumentOutOfRangeException` for a negative timeout.

### Added

- `WithTimeout(this Task<Result>, TimeSpan, Error, CancellationToken)`, the
  non-generic overload that was missing.

## [2.5.0] - 2026-08-07

### BREAKING CHANGE

**`ErrorCollection` accessors now throw `ObjectDisposedException` after `Dispose()`.**

Previously they kept working and returned whatever the pooled buffer happened to
contain, which in a server is another caller's data. Code that read after
disposal was already returning wrong values silently; it now fails loudly.

Affected members: `Count`, `HasErrors`, `AsSpan()`, `this[int]`, `First()`,
`ToArray()`.

`ErrorCollection` is a **struct**, so disposing any copy invalidates every copy.
Passing one to a method that disposes it leaves the caller's copy disposed too.

```csharp
// Before: read stale or foreign data, no error.
// Now:    throws ObjectDisposedException.
var errors = ErrorCollection.Create(list);
errors.Dispose();
var first = errors[0];

// Fix: finish reading before disposing.
using (var errors = ErrorCollection.Create(list))
{
    var first = errors[0];
}

// Or copy out what you need first.
Error[] snapshot;
using (var errors = ErrorCollection.Create(list))
{
    snapshot = errors.ToArray();
}
```

Check with `errors.IsDisposed` if ownership is unclear. Collections created by
`Create(Error)` or `Create(params Error[])` never use the pool and are
unaffected.

### Fixed (Critical)

- **`ErrorCollection` could read another caller's data after disposal.** `Dispose()`
  returns the buffer to `ArrayPool.Shared` but the struct kept the reference, so
  `Count`, the indexer, `AsSpan()`, `First()` and `ToArray()` continued to work and
  returned whatever the next renter wrote. Across requests that is one caller
  reading another's errors. All accessors now throw `ObjectDisposedException`.
  Because `ErrorCollection` is a struct, disposing any copy invalidates them all,
  which is now enforced rather than silent.

### Fixed

- **`Result<T>` and `Result` allocated on every equality comparison.** Neither
  overrode `Equals` or `GetHashCode`, so both fell through to reflection-based
  `ValueType.Equals`: 320 bytes per call, in a library whose guarantee is zero
  allocation. Any `HashSet`, dictionary key, `Contains` or `Distinct` paid it.
  Both now implement `IEquatable<>` with `==`, `!=` and `GetHashCode`. Measured
  320,000 bytes to 0 over 1,000 comparisons.
- **Corrected the thread-safety claim.** The package description, README and XML
  docs described `Result<T>` as thread-safe. It is immutable and safe to read
  concurrently, but it is 32-48 bytes, so concurrently reassigning a shared field
  can tear. A test observed 256,854 torn reads in 1.5 seconds. The docs now state
  the actual guarantee.
- **Corrected the GC pressure figure.** The README claimed 25 GB/sec saved at
  100k req/sec. From its own stated FluentResults allocation rate the correct
  figure is 18-38 MB/sec, roughly 1000x smaller.
- **Malformed XML doc comments** in `ResultExtensions` never compiled, because
  documentation generation had never been enabled.

### Added

- **Trimming and Native AOT support.** All packages except `Verdict.Json` are
  `IsTrimmable` and `IsAotCompatible` and publish clean under `PublishAot`.
  `ResultJsonConverter<T>` now resolves `JsonTypeInfo` from the caller's options
  rather than calling reflection-based `JsonSerializer`, and
  `AddVerdictConverter<T>()` / `AddVerdictResultConverter()` give an AOT-safe
  registration path. The convenience factory is annotated `[RequiresDynamicCode]`.
  Verified with a real `PublishAot` binary.
- **XML documentation now ships.** `GenerateDocumentationFile` was not set on any
  project, so every `///` comment was discarded at pack time and consumers got no
  IntelliSense.
- **SourceLink, symbol packages and deterministic builds** via a new
  `Directory.Build.props`, which is also the single source of the version.
- `ErrorCollection.IsDisposed`.

### Changed

- **The publish workflow now runs the tests** before packing. It previously went
  restore, build, pack, push.
- **The release version comes from `Directory.Build.props`**, not a hand-typed
  workflow input, and the tag is checked against it. Previously the published
  version existed nowhere in source: `csproj` said 2.3.0 while nuget.org had 2.4.0.
- `TreatWarningsAsErrors` on all shipping projects.

### Known limitations

- `Error.Exception` is a public property, so System.Text.Json's source generator
  descends into `System.Exception` and emits two `IL2026` warnings for
  `TargetSite`. Harmless at runtime; `ErrorJsonConverter` never serializes it.
  Replacing the property with a method is planned for the next major version.

## [2.4.0] - 2026-03-02

### Fixed (Critical)

- **Fixed double-dispose pool corruption in `ErrorCollection`**: Introduced `RentalTracker` reference-type wrapper with `Interlocked.Exchange` to ensure idempotent disposal. All struct copies now share the same tracker, preventing the same array from being returned to `ArrayPool` twice.
- **Fixed `clearArray: false` retaining `Exception` references in pool**: Changed all `ArrayPool.Return` calls to use `clearArray: true`, preventing GC from retaining exception objects referenced through un-cleared pooled arrays.
- **Fixed RFC 7807 compliance**: Added `contentType: "application/problem+json"` to all ProblemDetails responses in `ResultExtensions`, making responses compliant with the RFC 7807 specification.
- **Fixed `CreatedResult`/`AcceptedResult` empty `Location` header**: 201/202 responses without a location URI now return `ObjectResult` instead of `CreatedResult(string.Empty, ...)`. Added `locationUri` parameter to `ToActionResult` for proper REST semantics when a location is available.

### Performance

- **Fixed `ImmutableDictionary.Create<K,V>().Add()` double allocation**: Replaced with `ImmutableDictionary<string, object>.Empty.Add()` in `RichResult`, `RichResultNonGeneric`, and `SuccessInfo` to avoid allocating an intermediate empty dictionary on first metadata entry.
- **Fixed `WithCustomError` O(N) intermediate allocations**: Replaced per-entry `WithErrorMetadata` loop with `ImmutableDictionary.CreateBuilder()` in `IErrorMetadata.cs`, reducing N intermediate dictionary allocations to 1. Added internal `WithErrorMetadataBulk` method to `RichResult<T>` and `RichResult`.
- **Fixed `ResultLogger` to use `LoggerMessage.Define`**: Replaced all direct `logger.LogDebug`/`LogInformation`/`LogError` calls with pre-compiled `LoggerMessage.Define` delegates, eliminating `object[]` allocations on every log call.
- **Removed LINQ from zero-allocation core**: Replaced `code.All(...)` in `Error.IsValidErrorCode` with a manual `foreach` loop. Removed unused `using System.Linq` from `Error.cs` and `ValidationExtensions.cs`.

### Improved

- **Added missing ProblemDetails entries**: Added `GetProblemType`/`GetTitle` entries for HTTP 402, 429, 502, 503, 504 status codes. Updated all RFC URIs from obsolete RFC 7231 to current RFC 9110.

### Testing

- All 525 tests passing (2 new tests added for `locationUri` feature)
- New tests for `ToActionResult` with `locationUri` parameter (Created and Accepted responses)

---

## [2.3.0] - 2026-01-18

### Security Hardening

- **[Obsolete] Warnings**: Added deprecation warnings to `FromException` methods that expose raw exception messages
- **Secure-by-Default**: `TryExtensions` now sanitizes exception messages by default
- **Null Logger Handling**: `ResultLogger` now throws `ArgumentNullException` instead of silently handling null loggers

### Performance (Zero-Allocation Improvements)

- Replaced LINQ allocations in `CombineExtensions.Merge` with manual loops
- Fixed double allocation in `ErrorCollection.Create(IEnumerable)`
- Added fast paths for arrays and `ICollection<Error>` in `ErrorCollection`
- Changed `SuccessInfo` to use `ImmutableDictionary` instead of `Dictionary` copy
- Pre-allocate array in `ProblemDetailsFactory.CreateFromMultiResult`

### Fixed

- Fixed race condition in `ProblemDetailsFactory` using `Interlocked.Exchange`
- Fixed null handling in `ErrorCollection.Create` to throw `ArgumentNullException`
- Removed dead code `ResultConfiguration.cs` from Verdict.Rich

### Testing

- All 523 tests passing (176 new tests added since 2.1.0)
- **Production Readiness Tests** for Extensions, Json, AspNetCore packages
  - Disposal patterns and thread-safety validation
  - Copy semantics and concurrent access patterns
  - Large payload handling and edge cases
- **Security Edge Case Tests** for Async, Fluent, and Json extensions
  - Cancellation token edge cases
  - Timeout boundary tests
  - Malformed JSON handling
  - Deep chaining and pattern matching tests

### Examples

- Added `ZeroAllocationExample` demonstrating stack-based struct usage
- Added `ThreadSafeUsageExample` for concurrent access patterns
- Added `ProperDisposalExample` for ArrayPool management
- Added `ProductionTryPatternExample` for sanitized exception handling

---

## [2.2.0] - 2026-01-15

### Added

#### New Package: Verdict.Json

A new package for System.Text.Json serialization of Result types:

- `ResultJsonConverter<T>` - Serializes `Result<T>` with `isSuccess`, `value`, and `error` properties
- `ResultNonGenericJsonConverter` - Serializes non-generic `Result`
- `ErrorJsonConverter` - Serializes `Error` with `code`, `message` properties
- `ResultJsonConverterFactory` - Auto-detects and applies correct converter
- `VerdictJsonExtensions.AddVerdictConverters()` - Easy `JsonSerializerOptions` configuration

```csharp
var options = new JsonSerializerOptions().AddVerdictConverters();
var json = JsonSerializer.Serialize(Result<int>.Success(42), options);
// {"isSuccess":true,"value":42}
```

#### Security Features (Verdict Core)

- **Error Sanitization**: `Error.FromException(exception, sanitize: true)` - Prevents leaking sensitive exception details
- **Error Code Validation**: `Error.CreateValidated(code, message)` - Validates codes contain only alphanumeric characters and underscores
- **Validation Helper**: `Error.ValidateErrorCode(code)` - Static validation method
- **Code Checking**: `Error.IsValidErrorCode(code)` - Returns bool without throwing

#### ASP.NET Core Enhancements

- **VerdictProblemDetailsOptions** - Configure ProblemDetails generation:
  - `IncludeExceptionDetails` (default: false) - Hide exception types in production
  - `IncludeStackTrace` (default: false) - Hide stack traces in production
  - `IncludeErrorCode` (default: true) - Include error codes in extensions
  - `IncludeErrorMessage` (default: true) - Show/hide error messages
  - `GenericServerErrorMessage` - Customizable fallback message
- **ServiceCollectionExtensions** - DI registration helpers
- **Thread-safe ErrorStatusCodeMapper** - Safe for concurrent use

#### Async Extensions (Verdict.Async)

CancellationToken and timeout support for async chains:

- `MapAsync<T, K>(Func<T, CancellationToken, Task<K>>, CancellationToken)`
- `BindAsync<T, K>(Func<T, CancellationToken, Task<Result<K>>>, CancellationToken)`
- `TapAsync(Func<T, CancellationToken, Task>, CancellationToken)`
- `EnsureAsync(Func<T, CancellationToken, Task<bool>>, Error, CancellationToken)`
- `WithTimeout(TimeSpan)` - Timeout wrapper for async operations

```csharp
await GetUserAsync(id)
    .BindAsync((user, ct) => ValidateAsync(user, ct), cancellationToken)
    .MapAsync((user, ct) => TransformAsync(user, ct), cancellationToken);
```

#### Validation Extensions (Verdict.Extensions)

- `Ensure<T>(Func<T, bool>, Func<T, Error>)` - Dynamic error factory for context-aware error messages
- `Ensure<T>` overload for `MultiResult<T>` with error factory

```csharp
result.Ensure(
    user => user.Age >= 18,
    user => new Error("UNDERAGE", $"User {user.Name} must be 18+, but is {user.Age}"));
```

### Improved

- JSON deserialization validation - Throws `JsonException` when `isSuccess=false` but error is missing
- Better LINQ readability with `.All()` positive logic pattern
- Enhanced XML documentation throughout

### Fixed

- JSON deserialization now validates required fields to prevent invalid Result states
- Removed unused `hasValueProperty` variable in `ResultJsonConverter`

### Testing

- All 347 tests passing (65 new tests added)
- Comprehensive JSON serialization/deserialization tests
- Error sanitization and validation tests
- CancellationToken and timeout tests
- Dynamic error factory tests

### Benchmarks

- Added competitive JSON serialization benchmarks
- Verdict.Json performance compared against manual serialization

---

## [2.1.0] - 2026-01-09

### BREAKING CHANGES

#### Critical Bug Fixes for Production Safety

This release fixes **3 critical issues** that could cause memory corruption, resource leaks, and silent bugs. While these are breaking changes, they only affect a small portion of the API and significantly improve reliability.

**1. Fixed ArrayPool Memory Corruption (Critical - CVE Pending)**

`ErrorCollection.Dispose()` previously used `clearArray: true`, which could cause data corruption when structs were copied.

**Changed:**
- `ErrorCollection.Dispose()` now uses `clearArray: false` to prevent corruption
- No code changes required (internal change)
- Fixes potential data leaks in concurrent scenarios

**2. Removed IDisposable Anti-Pattern from MultiResult (Critical)**

`MultiResult<T>` and `MultiResult` implementing `IDisposable` was an anti-pattern that broke disposal semantics due to struct copy-by-value behavior.

**API Changes:**
- `MultiResult<T>` no longer implements `IDisposable`
- `MultiResult` no longer implements `IDisposable`
- `Dispose()` method renamed to `DisposeErrors()`

**Migration:**
```csharp
// BEFORE (v2.0)
using var result = MultiResult<int>.Failure(errors);
result.Dispose();

// AFTER (v2.1)
var result = MultiResult<int>.Failure(errors);
result.DisposeErrors();
```

**Impact:** Low - Most users don't dispose results. See [MIGRATION_v2.0_to_v2.1.md](docs/MIGRATION_v2.0_to_v2.1.md) for details.

**3. Added Validation for Default Struct State (Critical)**

`default(Result<T>)` created invalid states that led to silent bugs.

**Changed:**
- Accessing `Error` property on default-initialized `Result<T>` now throws `InvalidOperationException` with helpful message
- Prevents silent bugs from uninitialized results

**Exception Message:**
```
InvalidOperationException: Result is in invalid state (likely from default struct initialization).
Always use Result<T>.Success() or Result<T>.Failure() to create results.
```

**Impact:** Very Low - Rare pattern. Helps catch bugs early.

### Improved

- Better error messages for `ErrorCollection` index out of range exceptions
- Enhanced XML documentation for disposal semantics
- Added warnings about struct copy behavior

### Fixed

- **Security:** Memory corruption vulnerability in `ErrorCollection` when structs are copied
- **Reliability:** Resource leaks from broken IDisposable pattern on structs
- **Correctness:** Silent bugs from default struct initialization

### Documentation

- Added comprehensive migration guide: [docs/MIGRATION_v2.0_to_v2.1.md](docs/MIGRATION_v2.0_to_v2.1.md)
- Added code review and improvement plan: [docs/code_review_and_improvement_plan.md](docs/code_review_and_improvement_plan.md)
- Updated benchmark results: [docs/benchmark_results_v2.0.md](docs/benchmark_results_v2.0.md)

### Testing

- All 282 tests passing
- Added validation for disposal edge cases
- Verified zero allocation promise maintained

---

## [2.0.0] - 2026-01-02

### BREAKING CHANGES

#### Verdict.Rich Package Redesign

The Rich package has been completely redesigned to fix a critical memory leak vulnerability (CVSS 7.5). Metadata is now embedded directly in the `RichResult<T>` struct instead of using external storage.

**API Changes:**

1. **Return Type Changes**
   - `Result<T>.WithSuccess(string)` now returns `RichResult<T>` (was `Result<T>`)
   - `Result<T>.WithErrorMetadata(string, object)` now returns `RichResult<T>` (was `Result<T>`)
   - `Result.WithSuccess(string)` now returns `RichResult` (was `Result`)
   - `Result.WithErrorMetadata(string, object)` now returns `RichResult` (was `Result`)

2. **Method to Property Changes**
   - `result.GetSuccesses()` → `result.Successes` (now a property)
   - `result.GetErrorMetadata()` → `result.ErrorMetadata` (now a property)

**Migration Guide:**

```csharp
// BEFORE (v1.0):
Result<int> result = Result<int>.Success(42)
    .WithSuccess("Step 1")
    .WithSuccess("Step 2");
var successes = result.GetSuccesses();
var metadata = result.GetErrorMetadata();

// AFTER (v2.0):
RichResult<int> result = Result<int>.Success(42)
    .WithSuccess("Step 1")
    .WithSuccess("Step 2");
var successes = result.Successes;      // Property instead of method
var metadata = result.ErrorMetadata;   // Property instead of method
```

**Implicit Conversions:**

The new design includes implicit conversions for easier migration:

```csharp
// Auto-converts Result<T> to RichResult<T>
RichResult<int> rich = Result<int>.Success(42);

// Auto-converts back (metadata is lost)
Result<int> plain = rich;
```

### Fixed

- **CRITICAL**: Fixed memory leak in Verdict.Rich metadata storage (CWE-401)
  - Replaced `ConcurrentDictionary` with embedded `ImmutableList` and `ImmutableDictionary`
  - Eliminated unbounded memory growth in long-running applications
  - Fixed metadata cross-contamination between Result instances with equal values
  - CVSS v3.1 Score: 7.5 (High) → 0.0 (None)

### Added

- New `RichResult<T>` struct with embedded metadata
- New `RichResult` (non-generic) struct with embedded metadata
- Implicit conversions between `Result<T>` and `RichResult<T>`
- `System.Collections.Immutable` dependency for efficient metadata operations

### Changed

- Verdict.Rich now uses embedded metadata architecture
- All 282 tests pass (previously 278/282 due to vulnerability)
- Improved thread safety through immutable design

### Removed

- Deleted `ResultMetadata.cs` (external storage no longer needed)
- Removed `GetSuccesses()` method (replaced with `Successes` property)
- Removed `GetErrorMetadata()` method (replaced with `ErrorMetadata` property)

---

## [1.0.0] - 2025-12-26

### Added
- **Core Library**: High-performance, zero-allocation `Result<T>` and `Result` implementations.
- **Extensions Package**: Functional composition helpers (`Map`, `Bind`, `Tap`, `Combine`, `Validation`).
- **Logging Package**: High-performance logging extensions using `LoggerMessage.Define`.
- **AspNetCore Package**: Minimal API and MVC integration with RFC 7807 Problem Details support.
- **Async Package**: First-class `Task<Result<T>>` support for seamless async pipelines.
- **Rich Package**: Externalized metadata support for adding success messages and error context without bloating the Result struct.
- **Fluent Package**: Functional pattern matching and chainable API enhancements.
- **Comprehensive Docs**: `SECURITY.md`, `README.md` enhancements, and architectural decision guides.

### Performance
- Zero-allocation success path.
- Minimal overhead for failure path (no stack trace generation unless explicitly requested).
- Optimized for L1/L2 cache locality using small, stack-allocated structs.
- Outperforms popular alternatives like `FluentResults` in high-throughput scenarios.

### Fixed
- CS8618 warning in `Result.cs`.
- Minor bugs in Result deconstruction.

---
[2.4.0]: https://github.com/BaryoDev/Verdict/releases/tag/v2.4.0
[2.3.0]: https://github.com/BaryoDev/Verdict/releases/tag/v2.3.0
[2.2.0]: https://github.com/BaryoDev/Verdict/releases/tag/v2.2.0
[2.1.0]: https://github.com/BaryoDev/Verdict/releases/tag/v2.1.0
[2.0.0]: https://github.com/BaryoDev/Verdict/releases/tag/v2.0.0
[1.0.0]: https://github.com/BaryoDev/Verdict/releases/tag/v1.0.0
