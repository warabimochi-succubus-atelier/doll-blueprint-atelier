using System.Text.Json.Nodes;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Tests;

public class JsonTests
{
    [Fact]
    public void Round_trip_keeps_the_design()
    {
        var bp = BlueprintGenerator.Create(420, 6.5);
        bp.Meta.Name = "テスト人形";
        var back = BlueprintJson.Deserialize(BlueprintJson.Serialize(bp));
        Assert.Equal(BlueprintJson.Serialize(bp), BlueprintJson.Serialize(back));
        Assert.Equal("テスト人形", back.Meta.Name);
    }

    [Fact]
    public void Keys_are_camel_case_and_enums_are_names()
    {
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5));
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"crown\": 420", json);
        Assert.Contains("\"landmark\": \"knee\"", json);
        Assert.Contains("\"thigh.front.outer\"", json);
        Assert.Contains("\"paper\": \"a4\"", json);
        Assert.DoesNotContain("\\u", json); // Japanese written as is
    }

    [Fact]
    public void Unknown_keys_survive_a_save()
    {
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5));
        json = json.Insert(1, "\n  \"futureFeature\": { \"a\": 1 },");
        var bp = BlueprintJson.Deserialize(json);
        Assert.Contains("\"futureFeature\"", BlueprintJson.Serialize(bp));
    }

    [Fact]
    public void Old_scale_preset_is_dropped_on_load()
    {
        // Files saved before SPEC 11.1 D25 carry params.scalePreset; the design is now set by total height and heads tall
        var json = JsonNode.Parse(BlueprintJson.Serialize(BlueprintGenerator.Create(600, 7)))!.AsObject();
        json["params"]!.AsObject()["scalePreset"] = "1/3";
        var back = BlueprintJson.Deserialize(json.ToJsonString());
        Assert.Equal(600, back.Params.TotalHeight);
        Assert.Equal(7, back.Params.HeadsTall);
        Assert.True(back.Extra is null || !back.Extra.ContainsKey("scalePreset"));
        Assert.DoesNotContain("scalePreset", BlueprintJson.Serialize(back));
    }

    [Fact]
    public void Print_info_shows_total_height_and_heads_tall_only()
    {
        var info = Sheets.OutputDocument.Info(BlueprintGenerator.Create(420, 6.5), new DateOnly(2026, 12, 1));
        Assert.Equal("全高 420 mm・6.5 頭身", info.SizeText);
    }

    [Fact]
    public void Newer_schema_is_refused_with_a_message()
    {
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5)).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99");
        var ex = Assert.Throws<BlueprintFormatException>(() => BlueprintJson.Deserialize(json));
        Assert.Contains("新しい版", ex.Message);
    }

    /// <summary>A file from elsewhere with a wrong type or a missing part gives a message, not a crash.</summary>
    [Theory]
    [InlineData("format", "1")]
    [InlineData("schemaVersion", "\"x\"")]
    [InlineData("params", "null")]
    [InlineData("meta", "null")]
    [InlineData("contours", "null")]
    [InlineData("joints", "[]")]
    [InlineData("images", "{\"a\": null}")]
    [InlineData("underlays", "{\"front\": null}")]
    public void Broken_values_are_refused_with_a_message(string key, string value)
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5)))!.AsObject();
        json[key] = JsonNode.Parse(value);
        Assert.Throws<BlueprintFormatException>(() => BlueprintJson.Deserialize(json.ToJsonString()));
    }

    [Fact]
    public void Null_control_point_is_refused_with_a_message()
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5)))!.AsObject();
        var contour = json["contours"]!.AsObject().First().Value!.AsObject();
        contour["points"]!.AsArray().Add(null);
        Assert.Throws<BlueprintFormatException>(() => BlueprintJson.Deserialize(json.ToJsonString()));
    }

    /// <summary>Numbers far out of any real design (which would stall the 10 mm grid loops) are refused on reading.</summary>
    [Theory]
    [InlineData("1e17")]
    [InlineData("-1e17")]
    [InlineData("1e400")]
    public void Out_of_range_number_is_refused_with_a_message(string number)
    {
        var json = JsonNode.Parse(BlueprintJson.Serialize(BlueprintGenerator.Create(420, 6.5)))!.AsObject();
        var landmarks = json["landmarks"]!.AsObject();
        string key = landmarks.First().Key;
        string text = json.ToJsonString().Replace($"\"{key}\":{landmarks[key]!.ToJsonString()}", $"\"{key}\":{number}");
        Assert.Contains(number, text);
        Assert.Throws<BlueprintFormatException>(() => BlueprintJson.Deserialize(text));
    }
}
