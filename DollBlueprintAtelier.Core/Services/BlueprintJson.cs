using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Services;

/// <summary>
/// Saves and reads the design JSON (SPEC 4.1): camelCase keys, enum values as names, Japanese written as is.
/// </summary>
public static class BlueprintJson
{
    public const string FileExtension = ".blueprint.json";

    public static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }

    public static string Serialize(Blueprint bp) => JsonSerializer.Serialize(bp, Options);

    /// <exception cref="BlueprintFormatException">The text is not a design file this version can read.</exception>
    public static Blueprint Deserialize(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            throw new BlueprintFormatException("JSON として読めません: " + ex.Message, ex);
        }
        if (root is not JsonObject obj)
            throw new BlueprintFormatException("設計データの形式ではありません。");
        if (obj["format"]?.GetValue<string>() is string format && format != Blueprint.FormatName)
            throw new BlueprintFormatException($"別のアプリの形式です（format: {format}）。");

        int version = obj["schemaVersion"]?.GetValue<int>() ?? 1;
        if (version > Blueprint.CurrentSchemaVersion)
            throw new BlueprintFormatException(
                $"新しい版のアプリで保存されたファイルです（schemaVersion {version}）。アプリを更新してください。");
        Migrate(obj, version);

        try
        {
            var bp = obj.Deserialize<Blueprint>(Options) ?? throw new BlueprintFormatException("設計データが空です。");
            bp.SchemaVersion = Blueprint.CurrentSchemaVersion;
            // A file from an earlier version may lack parts added since (e.g. shin and foot): give them defaults
            Proportions.BlueprintGenerator.EnsureParts(bp);
            return bp;
        }
        catch (JsonException ex)
        {
            throw new BlueprintFormatException("設計データの内容が読めません: " + ex.Message, ex);
        }
    }

    /// <summary>Brings an older file up to <see cref="Blueprint.CurrentSchemaVersion"/>.</summary>
    private static void Migrate(JsonObject obj, int fromVersion)
    {
        _ = fromVersion;
        // Cross-section gauges were removed (SPEC 11.1 D24): drop their heights so saving does not carry them along
        obj.Remove("sections");
        // Scale presets were removed (SPEC 11.1 D25): the design is set by the total height and heads-tall value
        (obj["params"] as JsonObject)?.Remove("scalePreset");
    }

    /// <summary>Deep copy through JSON (used for undo snapshots).</summary>
    public static Blueprint Clone(Blueprint bp) => Deserialize(Serialize(bp));
}

public sealed class BlueprintFormatException : Exception
{
    public BlueprintFormatException(string message, Exception? inner = null) : base(message, inner) { }
}
