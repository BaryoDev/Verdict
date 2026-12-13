using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Verdict.Json;

/// <summary>
/// JSON converter for non-generic Result type using System.Text.Json.
/// </summary>
public class ResultNonGenericJsonConverter : JsonConverter<Result>
{
    private readonly ErrorJsonConverter _errorConverter;

    /// <summary>
    /// Initializes a new instance of the ResultNonGenericJsonConverter class.
    /// </summary>
    public ResultNonGenericJsonConverter()
    {
        _errorConverter = new ErrorJsonConverter();
    }

    /// <summary>
    /// Initializes a new instance of the ResultNonGenericJsonConverter class with custom error converter.
    /// </summary>
    /// <param name="errorConverter">The error converter to use.</param>
    public ResultNonGenericJsonConverter(ErrorJsonConverter errorConverter)
    {
        _errorConverter = errorConverter ?? throw new ArgumentNullException(nameof(errorConverter));
    }

    /// <inheritdoc />
    public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected StartObject token");
        }

        bool? isSuccess = null;
        var sawError = false;
        Error error = default;
        var errorComplete = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!isSuccess.HasValue)
                {
                    throw new JsonException("Missing 'isSuccess' property");
                }

                if (isSuccess.Value)
                {
                    // Same rule as ResultJsonConverter<T>: a success that also
                    // supplies an error is rejected, not read as a success.
                    if (sawError)
                    {
                        throw new JsonException(
                            "Unexpected 'error' property for success result (isSuccess=true)");
                    }

                    return Result.Success();
                }
                
                // An error object with both fields present is a failure, even
                // when both are empty strings. One missing, null or lacking
                // either field is not.
                if (!errorComplete && string.IsNullOrEmpty(error.Code) && string.IsNullOrEmpty(error.Message))
                {
                    throw new JsonException("Missing 'error' property for failure result (isSuccess=false)");
                }

                return Result.Failure(error);
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected PropertyName token");
            }

            var propertyName = reader.GetString();
            reader.Read();

            switch (propertyName?.ToLowerInvariant())
            {
                case "issuccess":
                    if (isSuccess.HasValue)
                    {
                        throw new JsonException("Duplicate 'isSuccess' property");
                    }

                    isSuccess = reader.GetBoolean();
                    break;
                case "error":
                    if (sawError)
                    {
                        throw new JsonException("Duplicate 'error' property");
                    }

                    error = ErrorJsonConverter.ReadError(ref reader, out errorComplete);
                    sawError = true;
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        throw new JsonException("Expected EndObject token");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Result value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteBoolean("isSuccess", value.IsSuccess);

        if (value.IsFailure)
        {
            writer.WritePropertyName("error");
            _errorConverter.Write(writer, value.Error, options);
        }

        writer.WriteEndObject();
    }
}
