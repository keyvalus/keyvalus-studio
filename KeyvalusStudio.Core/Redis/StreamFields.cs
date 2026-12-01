using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace KeyvalusStudio.Core.Redis;

/// <summary>Converts a stream entry's fields to and from the text the key document and dialogs show.</summary>
public static class StreamFields
{
    /// <summary>
    /// The fields as a compact JSON object. Written by hand rather than through JObject because a
    /// stream entry may repeat a field name, which JObject would refuse.
    /// </summary>
    public static string ToJson(IEnumerable<(string Field, string Value)> fields)
    {
        var text = new StringBuilder();

        using (var writer = new JsonTextWriter(new StringWriter(text)))
        {
            writer.Formatting = Formatting.None;
            writer.WriteStartObject();

            foreach (var (field, value) in fields)
            {
                writer.WritePropertyName(field ?? "");
                writer.WriteValue(value);
            }

            writer.WriteEndObject();
        }

        return text.ToString();
    }

    /// <summary>
    /// Reads fields typed into a dialog: a JSON object ({"field": "value", ...}, where non-string
    /// values are kept as their JSON text), or one "field value" pair per line, split at the first
    /// space, tab or '='.
    /// </summary>
    public static bool TryParse(string text, out List<(string Field, string Value)> fields, out string error)
    {
        fields = [];
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Enter at least one field.";
            return false;
        }

        var trimmed = text.Trim();

        if (trimmed.StartsWith('{'))
        {
            try
            {
                // Read property by property rather than through JObject, which keeps only the last
                // of repeated names; ToJson writes them all, and a stream entry may repeat a field.
                using var reader = new JsonTextReader(new StringReader(trimmed));
                
                reader.DateParseHandling = DateParseHandling.None;

                if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
                {
                    throw new JsonReaderException("Expected a JSON object.");
                }

                while (reader.Read() && reader.TokenType != JsonToken.EndObject)
                {
                    if (reader.TokenType != JsonToken.PropertyName)
                    {
                        throw new JsonReaderException($"Unexpected {reader.TokenType} at position {reader.LinePosition}.");
                    }

                    var name = (string)reader.Value;

                    if (!reader.Read())
                    {
                        throw new JsonReaderException($"Unexpected end of content after \"{name}\".");
                    }

                    var token = JToken.ReadFrom(reader);

                    fields.Add((name, token.Type == JTokenType.String ? (string)token : token.ToString(Formatting.None)));
                }

                if (reader.TokenType != JsonToken.EndObject)
                {
                    throw new JsonReaderException("Unexpected end of content: the object is not closed.");
                }

                if (reader.Read())
                {
                    throw new JsonReaderException("Unexpected text after the object.");
                }
            }
            catch (JsonReaderException ex)
            {
                error = $"The JSON object could not be read: {ex.Message}";
                return false;
            }
        }
        else
        {
            var number = 0;

            foreach (var rawLine in trimmed.Split('\n'))
            {
                number++;
                // Indentation is not part of the field name.
                var line = rawLine.TrimEnd('\r').TrimStart();

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var split = line.IndexOfAny([' ', '\t', '=']);

                if (split <= 0)
                {
                    error = $"Line {number} needs a field and a value, e.g. \"name Ann\".";
                    return false;
                }

                fields.Add((line[..split], line[(split + 1)..]));
            }
        }

        if (fields.Count == 0)
        {
            error = "Enter at least one field.";
            return false;
        }

        return true;
    }
}
