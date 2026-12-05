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

    /// <summary>
    /// Largest absolute value of any number a design file may hold. Lengths are mm on a doll of at most 2 m and image
    /// sizes at most a few thousand px, so this is far above any real value, yet low enough that the drawing loops
    /// (grids every 10 mm, pages per sheet) stay small and keep moving.
    /// </summary>
    public const double MaxAbsNumber = 1e6;

    /// <summary>
    /// <see cref="Options"/> for reading, which also refuses null where the model has no null (e.g. "params": null),
    /// so a broken file stops here instead of failing later while drawing.
    /// </summary>
    private static readonly JsonSerializerOptions ReadOptions = new(Options) { RespectNullableAnnotations = true };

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
    public static Blueprint Deserialize(string json) => Deserialize(json, trusted: false);

    /// <param name="trusted">
    /// Written by this app a moment ago (undo snapshots, copies): read without the checks meant for files from
    /// elsewhere (number limits, whether it can be drawn), so undo never refuses a state the editor was just in.
    /// </param>
    internal static Blueprint Deserialize(string json, bool trusted)
    {
        try
        {
            return DeserializeCore(json, trusted);
        }
        // A file from elsewhere may have a value of the wrong type ("format": 1) or a part set to null: those come up
        // as other exceptions from System.Text.Json or from filling in defaults, and must not end the app.
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or NotSupportedException
                                       or ArgumentException or NullReferenceException or InvalidCastException
                                       or OverflowException or IndexOutOfRangeException)
        {
            throw new BlueprintFormatException("設計データの内容が読めません: " + ex.Message, ex);
        }
    }

    private static Blueprint DeserializeCore(string json, bool trusted)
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
        if (!trusted) CheckNumbers(obj);
        if (obj["format"]?.GetValue<string>() is string format && format != Blueprint.FormatName)
            throw new BlueprintFormatException($"別のアプリの形式です（format: {format}）。");

        int version = obj["schemaVersion"]?.GetValue<int>() ?? 1;
        if (version > Blueprint.CurrentSchemaVersion)
            throw new BlueprintFormatException(
                $"新しい版のアプリで保存されたファイルです（schemaVersion {version}）。アプリを更新してください。");
        Migrate(obj, version);

        try
        {
            var bp = obj.Deserialize<Blueprint>(ReadOptions) ?? throw new BlueprintFormatException("設計データが空です。");
            // Null inside collections is not covered by RespectNullableAnnotations
            if (bp.Joints.Values.Any(j => j is null) || bp.Underlays.Values.Any(u => u is null) ||
                bp.Images.Values.Any(i => i is null) ||
                bp.Contours.Values.Any(c => c is null || c.Points.Any(p => p is null)))
                throw new BlueprintFormatException("設計データに空の項目があります。");
            bp.SchemaVersion = Blueprint.CurrentSchemaVersion;
            // A file from an earlier version may lack parts added since (e.g. shin and foot): give them defaults
            Proportions.BlueprintGenerator.EnsureParts(bp);
            bp.Print.Normalize();
            if (!trusted) CheckDrawable(bp);
            return bp;
        }
        catch (JsonException ex)
        {
            throw new BlueprintFormatException("設計データの内容が読めません: " + ex.Message, ex);
        }
    }

    /// <summary>
    /// Refuses a design the editor cannot draw. Opening it would replace the work in progress with something every
    /// redraw fails on; kept in the autosave, it would fail every start.
    /// </summary>
    private static void CheckDrawable(Blueprint bp)
    {
        try
        {
            Editing.EditorScene.Build(bp);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException
                                       or KeyNotFoundException or NullReferenceException or ArithmeticException)
        {
            throw new BlueprintFormatException("設計データの形が壊れていて、表示できません: " + ex.Message, ex);
        }
    }

    /// <summary>Refuses a file holding a number out of <see cref="MaxAbsNumber"/> (or too large for a double).</summary>
    private static void CheckNumbers(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (_, child) in o) CheckNumbers(child);
                break;
            case JsonArray a:
                foreach (var child in a) CheckNumbers(child);
                break;
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                if (!v.TryGetValue(out double d) || !double.IsFinite(d) || Math.Abs(d) > MaxAbsNumber)
                    throw new BlueprintFormatException($"設計データに大きすぎる数値があります（{v.ToJsonString()}）。");
                break;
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
    public static Blueprint Clone(Blueprint bp) => Deserialize(Serialize(bp), trusted: true);
}

public sealed class BlueprintFormatException : Exception
{
    public BlueprintFormatException(string message, Exception? inner = null) : base(message, inner) { }
}
