using System;
using System.Text.Json;
using Verdict;

namespace Verdict.Json;

/// <summary>
/// Converter registration that works under trimming and Native AOT.
/// </summary>
/// <remarks>
/// <see cref="ResultJsonConverterFactory"/> builds converters with
/// <c>MakeGenericType</c>, which needs runtime code generation. Registering the
/// concrete closed generic instead means the AOT compiler can see every
/// instantiation at build time.
/// </remarks>
public static class VerdictJsonAotExtensions
{
    /// <summary>
    /// Registers converters for <see cref="Result{T}"/> and <see cref="Error"/>.
    /// Call once per value type you serialize.
    /// </summary>
    /// <typeparam name="T">The success value type.</typeparam>
    /// <param name="options">The options to add converters to.</param>
    /// <returns>The same options, for chaining.</returns>
    /// <example>
    /// <code>
    /// var options = new JsonSerializerOptions()
    ///     .AddVerdictConverter&lt;Order&gt;()
    ///     .AddVerdictConverter&lt;Customer&gt;()
    ///     .AddVerdictResultConverter();
    /// </code>
    /// </example>
    public static JsonSerializerOptions AddVerdictConverter<T>(this JsonSerializerOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        var errorConverter = new ErrorJsonConverter();
        options.Converters.Add(errorConverter);
        options.Converters.Add(new ResultJsonConverter<T>(errorConverter));
        return options;
    }

    /// <summary>
    /// Registers converters for the non-generic <see cref="Result"/> and
    /// <see cref="Error"/>.
    /// </summary>
    /// <param name="options">The options to add the converters to.</param>
    /// <returns>The same options, for chaining.</returns>
    public static JsonSerializerOptions AddVerdictResultConverter(this JsonSerializerOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        // The Error converter is registered here too, as it is in
        // AddVerdictConverter<T>. Without it an Error serialised on its own, or
        // as a property of another type, goes to the object serialiser, which
        // writes Error.Exception.
        var errorConverter = new ErrorJsonConverter();
        options.Converters.Add(errorConverter);
        options.Converters.Add(new ResultNonGenericJsonConverter(errorConverter));
        return options;
    }
}
