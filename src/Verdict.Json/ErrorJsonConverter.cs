using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Verdict.Json;

/// <summary>
/// JSON converter for Error type using System.Text.Json.
/// </summary>
public class ErrorJsonConverter : JsonConverter<Error>
{
    /// <summary>
    /// Gets or sets a value indicating whether to include exception details in the serialized error.
    /// Set this to <c>true</c> only in trusted or development environments where exposing internal
    /// exception information is acceptable; it should remain <c>false</c> in production for security reasons.
    /// </summary>
    public bool IncludeExceptionDetails { get; set; } = false;

    // The longest code Read accepts. Error bounds the message itself but not the
    // code, because a code set in source is trusted. One read from JSON is not.
    private const int MaxCodeLength = 256;

    // The most JSON text a code of MaxCodeLength can take: every UTF-16 unit
    // written as a six byte \uXXXX escape. Anything longer is over the bound
    // however it is written, so it is refused before the string is built.
    private const int MaxCodeBytes = MaxCodeLength * 6;

    /// <inheritdoc />
    public override Error Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => ReadError(ref reader, out _);

    // Also reports whether both "code" and "message" were present, so a Result
    // reader can tell an error written as empty strings from one that was not
    // written at all.
    internal static Error ReadError(ref Utf8JsonReader reader, out bool sawCodeAndMessage)
    {
        sawCodeAndMessage = false;

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected StartObject token");
        }

        string code = string.Empty;
        string message = string.Empty;
        var sawCode = false;
        var sawMessage = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                sawCodeAndMessage = sawCode && sawMessage;
                return new Error(code, message);
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Expected PropertyName token");
            }

            var propertyName = reader.GetString();
            reader.Read();

            switch (propertyName?.ToLowerInvariant())
            {
                case "code":
                    // A repeat used to take the last one, so a reader that takes
                    // the first saw a different code in the same bytes.
                    if (sawCode)
                    {
                        throw new JsonException("Duplicate 'code' property");
                    }

                    sawCode = true;

                    if (reader.TokenType == JsonTokenType.String
                        && (reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length) > MaxCodeBytes)
                    {
                        throw new JsonException($"Error code is longer than {MaxCodeLength} characters");
                    }

                    code = reader.GetString() ?? string.Empty;
                    if (code.Length > MaxCodeLength)
                    {
                        // Without a bound the code carried whatever size the
                        // sender chose into every log line and problem document.
                        throw new JsonException($"Error code is longer than {MaxCodeLength} characters");
                    }

                    foreach (var c in code)
                    {
                        // A code is written into log lines, so a control character in one
                        // forges a line the same way it would in a message. Reject it.
                        if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
                        {
                            throw new JsonException("Error code contains a control character");
                        }
                    }

                    break;
                case "message":
                    if (sawMessage)
                    {
                        throw new JsonException("Duplicate 'message' property");
                    }

                    sawMessage = true;
                    message = reader.GetString() ?? string.Empty;
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        throw new JsonException("Expected EndObject token");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Error value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("code", value.Code);
        writer.WriteString("message", value.Message);

        if (IncludeExceptionDetails && value.Exception != null)
        {
            writer.WriteString("exceptionType", value.Exception.GetType().Name);
            writer.WriteString("exceptionMessage", value.Exception.Message);
        }

        writer.WriteEndObject();
    }
}
