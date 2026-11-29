using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Tests;

public class JsonTests
{
    [Fact]
    public void Round_trip_keeps_the_design()
    {
        var bp = BlueprintGenerator.Create("1/4", 6.5);
        bp.Meta.Name = "テスト人形";
        var back = BlueprintJson.Deserialize(BlueprintJson.Serialize(bp));
        Assert.Equal(BlueprintJson.Serialize(bp), BlueprintJson.Serialize(back));
        Assert.Equal("テスト人形", back.Meta.Name);
    }

    [Fact]
    public void Keys_are_camel_case_and_enums_are_names()
    {
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create("1/4", 6.5));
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
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create("1/4", 6.5));
        json = json.Insert(1, "\n  \"futureFeature\": { \"a\": 1 },");
        var bp = BlueprintJson.Deserialize(json);
        Assert.Contains("\"futureFeature\"", BlueprintJson.Serialize(bp));
    }

    [Fact]
    public void Newer_schema_is_refused_with_a_message()
    {
        string json = BlueprintJson.Serialize(BlueprintGenerator.Create("1/4", 6.5)).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99");
        var ex = Assert.Throws<BlueprintFormatException>(() => BlueprintJson.Deserialize(json));
        Assert.Contains("新しい版", ex.Message);
    }
}
