using System;
using System.Threading;
using System.Threading.Tasks;

namespace Verdict.Async;

/// <summary>
/// Async extension methods for Result types.
/// </summary>
public static class AsyncResultExtensions
{
    // ==================== MapAsync ====================

    /// <summary>
    /// Maps the success value to a new value asynchronously.
    /// </summary>
    public static async Task<Result<K>> MapAsync<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, Task<K>> mapper)
    {
        if (mapper == null) throw new ArgumentNullException(nameof(mapper));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<K>.Failure(result.Error);

        var mappedValue = await mapper(result.Value).ConfigureAwait(false);
        return Result<K>.Success(mappedValue);
    }

    /// <summary>
    /// Maps the success value to a new value asynchronously with cancellation support.
    /// </summary>
    public static async Task<Result<K>> MapAsync<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<K>> mapper,
        CancellationToken cancellationToken)
    {
        if (mapper == null) throw new ArgumentNullException(nameof(mapper));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<K>.Failure(result.Error);

        cancellationToken.ThrowIfCancellationRequested();
        var mappedValue = await mapper(result.Value, cancellationToken).ConfigureAwait(false);
        return Result<K>.Success(mappedValue);
    }

    /// <summary>
    /// Maps the success value to a new value synchronously from an async result.
    /// </summary>
    public static async Task<Result<K>> Map<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, K> mapper)
    {
        if (mapper == null) throw new ArgumentNullException(nameof(mapper));

        var result = await resultTask.ConfigureAwait(false);
        return result.IsSuccess
            ? Result<K>.Success(mapper(result.Value))
            : Result<K>.Failure(result.Error);
    }

    // ==================== MatchAsync ====================

    /// <summary>
    /// Unwraps the result into a single value.
    /// </summary>
    /// <remarks>
    /// The terminal operation the async API was missing. Without it a pipeline
    /// had to be awaited into a local and matched in synchronous code, which is
    /// the shape the fluent API exists to avoid.
    /// <para>
    /// The <see cref="ValueTaskResultExtensions" /> overload of this is free when
    /// the antecedent has already completed. This one is not, because an
    /// <c>async Task</c> method allocates whether it waits or not.
    /// </para>
    /// </remarks>
    public static async Task<TOut> MatchAsync<T, TOut>(
        this Task<Result<T>> resultTask,
        Func<T, TOut> onSuccess,
        Func<Error, TOut> onFailure)
    {
        if (onSuccess == null) throw new ArgumentNullException(nameof(onSuccess));
        if (onFailure == null) throw new ArgumentNullException(nameof(onFailure));

        var result = await resultTask.ConfigureAwait(false);
        return result.IsSuccess ? onSuccess(result.Value) : onFailure(result.Error);
    }

    /// <summary>
    /// Unwraps the result into a single value with asynchronous handlers.
    /// </summary>
    public static async Task<TOut> MatchAsync<T, TOut>(
        this Task<Result<T>> resultTask,
        Func<T, Task<TOut>> onSuccess,
        Func<Error, Task<TOut>> onFailure)
    {
        if (onSuccess == null) throw new ArgumentNullException(nameof(onSuccess));
        if (onFailure == null) throw new ArgumentNullException(nameof(onFailure));

        var result = await resultTask.ConfigureAwait(false);
        return result.IsSuccess
            ? await onSuccess(result.Value).ConfigureAwait(false)
            : await onFailure(result.Error).ConfigureAwait(false);
    }

    /// <summary>
    /// Unwraps the result into a single value, honouring cancellation.
    /// </summary>
    public static async Task<TOut> MatchAsync<T, TOut>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<TOut>> onSuccess,
        Func<Error, CancellationToken, Task<TOut>> onFailure,
        CancellationToken cancellationToken)
    {
        if (onSuccess == null) throw new ArgumentNullException(nameof(onSuccess));
        if (onFailure == null) throw new ArgumentNullException(nameof(onFailure));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        return result.IsSuccess
            ? await onSuccess(result.Value, cancellationToken).ConfigureAwait(false)
            : await onFailure(result.Error, cancellationToken).ConfigureAwait(false);
    }

    // ==================== BindAsync ====================

    /// <summary>
    /// Binds the result to another async result-producing function.
    /// </summary>
    public static async Task<Result<K>> BindAsync<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, Task<Result<K>>> binder)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<K>.Failure(result.Error);

        return await binder(result.Value).ConfigureAwait(false);
    }

    /// <summary>
    /// Binds the result to another async result-producing function with cancellation support.
    /// </summary>
    public static async Task<Result<K>> BindAsync<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<Result<K>>> binder,
        CancellationToken cancellationToken)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<K>.Failure(result.Error);

        cancellationToken.ThrowIfCancellationRequested();
        return await binder(result.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Binds the result to a synchronous result-producing function.
    /// </summary>
    public static async Task<Result<K>> Bind<T, K>(
        this Task<Result<T>> resultTask,
        Func<T, Result<K>> binder)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        var result = await resultTask.ConfigureAwait(false);
        return result.IsSuccess
            ? binder(result.Value)
            : Result<K>.Failure(result.Error);
    }

    // ==================== TapAsync ====================

    /// <summary>
    /// Executes an async side effect on the success value.
    /// </summary>
    public static async Task<Result<T>> TapAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, Task> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsSuccess)
        {
            await action(result.Value).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Executes an async side effect on the success value with cancellation support.
    /// </summary>
    public static async Task<Result<T>> TapAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsSuccess)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await action(result.Value, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Executes a synchronous side effect on the success value.
    /// </summary>
    public static async Task<Result<T>> Tap<T>(
        this Task<Result<T>> resultTask,
        Action<T> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsSuccess)
        {
            action(result.Value);
        }

        return result;
    }

    /// <summary>
    /// Executes an async side effect on the error.
    /// </summary>
    public static async Task<Result<T>> TapErrorAsync<T>(
        this Task<Result<T>> resultTask,
        Func<Error, Task> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
        {
            await action(result.Error).ConfigureAwait(false);
        }

        return result;
    }

    // ==================== EnsureAsync ====================

    /// <summary>
    /// Ensures a condition is met asynchronously.
    /// </summary>
    public static async Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, Task<bool>> predicate,
        Error error)
    {
        if (predicate == null) throw new ArgumentNullException(nameof(predicate));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return result;

        var isValid = await predicate(result.Value).ConfigureAwait(false);
        return isValid
            ? result
            : Result<T>.Failure(error);
    }

    /// <summary>
    /// Ensures a condition is met asynchronously with cancellation support.
    /// </summary>
    public static async Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<bool>> predicate,
        Error error,
        CancellationToken cancellationToken)
    {
        if (predicate == null) throw new ArgumentNullException(nameof(predicate));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return result;

        cancellationToken.ThrowIfCancellationRequested();
        var isValid = await predicate(result.Value, cancellationToken).ConfigureAwait(false);
        return isValid
            ? result
            : Result<T>.Failure(error);
    }

    /// <summary>
    /// Ensures a condition is met asynchronously with code and message.
    /// </summary>
    public static Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, Task<bool>> predicate,
        string code,
        string message)
    {
        return resultTask.EnsureAsync(predicate, new Error(code, message));
    }

    /// <summary>
    /// Ensures a condition is met asynchronously with code, message, and cancellation support.
    /// </summary>
    public static Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<bool>> predicate,
        string code,
        string message,
        CancellationToken cancellationToken)
    {
        return resultTask.EnsureAsync(predicate, new Error(code, message), cancellationToken);
    }

    /// <summary>
    /// Ensures a condition is met asynchronously with a dynamically generated error.
    /// Useful when the error message needs to include information from the value being validated.
    /// </summary>
    public static async Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, Task<bool>> predicate,
        Func<T, Error> errorFactory)
    {
        if (predicate == null) throw new ArgumentNullException(nameof(predicate));
        if (errorFactory == null) throw new ArgumentNullException(nameof(errorFactory));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return result;

        var isValid = await predicate(result.Value).ConfigureAwait(false);
        return isValid
            ? result
            : Result<T>.Failure(errorFactory(result.Value));
    }

    /// <summary>
    /// Ensures a condition is met asynchronously with a dynamically generated error and cancellation support.
    /// </summary>
    public static async Task<Result<T>> EnsureAsync<T>(
        this Task<Result<T>> resultTask,
        Func<T, CancellationToken, Task<bool>> predicate,
        Func<T, Error> errorFactory,
        CancellationToken cancellationToken)
    {
        if (predicate == null) throw new ArgumentNullException(nameof(predicate));
        if (errorFactory == null) throw new ArgumentNullException(nameof(errorFactory));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return result;

        cancellationToken.ThrowIfCancellationRequested();
        var isValid = await predicate(result.Value, cancellationToken).ConfigureAwait(false);
        return isValid
            ? result
            : Result<T>.Failure(errorFactory(result.Value));
    }

    // ==================== Timeout Support ====================

    /// <summary>
    /// Applies a timeout to the result task. Returns a failure with the specified error if the timeout expires.
    /// </summary>
    public static async Task<Result<T>> WithTimeout<T>(
        this Task<Result<T>> resultTask,
        TimeSpan timeout,
        Error timeoutError)
    {
        return await RaceAgainstTimeout(resultTask, timeout, CancellationToken.None).ConfigureAwait(false)
            ? await resultTask.ConfigureAwait(false)
            : Result<T>.Failure(timeoutError);
    }

    /// <summary>
    /// Applies a timeout to the result task. Returns a failure with the specified code and message if the timeout expires.
    /// </summary>
    public static Task<Result<T>> WithTimeout<T>(
        this Task<Result<T>> resultTask,
        TimeSpan timeout,
        string code,
        string message)
    {
        return resultTask.WithTimeout(timeout, new Error(code, message));
    }

    /// <summary>
    /// Applies a timeout to the result task using a linked CancellationToken.
    /// The operation will be cancelled if either the timeout expires or the provided token is cancelled.
    /// </summary>
    public static async Task<Result<T>> WithTimeout<T>(
        this Task<Result<T>> resultTask,
        TimeSpan timeout,
        Error timeoutError,
        CancellationToken cancellationToken)
    {
        return await RaceAgainstTimeout(resultTask, timeout, cancellationToken).ConfigureAwait(false)
            ? await resultTask.ConfigureAwait(false)
            : Result<T>.Failure(timeoutError);
    }

    // ==================== Non-Generic Result Extensions ====================

    /// <summary>
    /// Binds a non-generic result to an async result-producing function.
    /// </summary>
    public static async Task<Result> BindAsync(
        this Task<Result> resultTask,
        Func<Task<Result>> binder)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result.Failure(result.Error);

        return await binder().ConfigureAwait(false);
    }

    /// <summary>
    /// Binds a non-generic result to an async result-producing function with cancellation support.
    /// </summary>
    public static async Task<Result> BindAsync(
        this Task<Result> resultTask,
        Func<CancellationToken, Task<Result>> binder,
        CancellationToken cancellationToken)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result.Failure(result.Error);

        cancellationToken.ThrowIfCancellationRequested();
        return await binder(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Binds a non-generic result to an async generic result-producing function.
    /// </summary>
    public static async Task<Result<T>> BindAsync<T>(
        this Task<Result> resultTask,
        Func<Task<Result<T>>> binder)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<T>.Failure(result.Error);

        return await binder().ConfigureAwait(false);
    }

    /// <summary>
    /// Binds a non-generic result to an async generic result-producing function with cancellation support.
    /// </summary>
    public static async Task<Result<T>> BindAsync<T>(
        this Task<Result> resultTask,
        Func<CancellationToken, Task<Result<T>>> binder,
        CancellationToken cancellationToken)
    {
        if (binder == null) throw new ArgumentNullException(nameof(binder));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsFailure)
            return Result<T>.Failure(result.Error);

        cancellationToken.ThrowIfCancellationRequested();
        return await binder(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes an async side effect on a non-generic result.
    /// </summary>
    public static async Task<Result> TapAsync(
        this Task<Result> resultTask,
        Func<Task> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsSuccess)
        {
            await action().ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Executes an async side effect on a non-generic result with cancellation support.
    /// </summary>
    public static async Task<Result> TapAsync(
        this Task<Result> resultTask,
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));

        cancellationToken.ThrowIfCancellationRequested();

        var result = await resultTask.ConfigureAwait(false);
        if (result.IsSuccess)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await action(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Applies a timeout to a non-generic result task.
    /// </summary>
    public static async Task<Result> WithTimeout(
        this Task<Result> resultTask,
        TimeSpan timeout,
        Error timeoutError)
    {
        return await RaceAgainstTimeout(resultTask, timeout, CancellationToken.None).ConfigureAwait(false)
            ? await resultTask.ConfigureAwait(false)
            : Result.Failure(timeoutError);
    }

    /// <summary>
    /// Fails a non-generic Result if the operation outlives the timeout, honouring
    /// the caller's cancellation token.
    /// </summary>
    public static async Task<Result> WithTimeout(
        this Task<Result> resultTask,
        TimeSpan timeout,
        Error timeoutError,
        CancellationToken cancellationToken)
    {
        return await RaceAgainstTimeout(resultTask, timeout, cancellationToken).ConfigureAwait(false)
            ? await resultTask.ConfigureAwait(false)
            : Result.Failure(timeoutError);
    }

    /// <summary>
    /// Races a task against a timer, returning true if the task won.
    /// </summary>
    /// <remarks>
    /// The task being raced was created by the caller, so this cannot cancel it;
    /// it can only stop waiting. On timeout the operation keeps running, and its
    /// outcome is observed to avoid an unobserved task exception.
    /// A caller cancelling is distinct from a timeout and is surfaced as
    /// OperationCanceledException rather than as a timeout failure. The
    /// operation is abandoned on that exit too, so it is observed there as well.
    /// </remarks>
    private static async Task<bool> RaceAgainstTimeout(
        Task resultTask,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (resultTask is null) throw new ArgumentNullException(nameof(resultTask));
        if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout,
                "Timeout must not be negative.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            Observe(resultTask);
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (resultTask.IsCompleted) return true;

        using var timerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delayTask = Task.Delay(timeout, timerCts.Token);

        var winner = await Task.WhenAny(resultTask, delayTask).ConfigureAwait(false);

        if (winner == resultTask)
        {
            timerCts.Cancel();
            Observe(delayTask);
            return true;
        }

        // The timer won, which means either the timeout elapsed or the caller
        // cancelled. Either way nothing awaits the operation from here on, so
        // it is observed before the throw. Cancellation is the caller's, not a
        // timeout.
        Observe(resultTask);
        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    /// <summary>
    /// Attaches a continuation that reads any fault, so a task we stopped waiting
    /// on cannot surface later as an unobserved task exception.
    /// </summary>
    private static void Observe(Task task)
    {
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
