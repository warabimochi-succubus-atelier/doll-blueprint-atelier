using System.Globalization;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Sheets;

/// <summary>Everything printed for a part: the template pages, then the gauge pages (SPEC 7.1).</summary>
public static class OutputDocument
{
    public static List<Page> ForPart(Blueprint bp, PartDefinition part, DateOnly? date = null) =>
        ForParts(bp, new[] { part }, date);

    /// <summary>For each part its template, then its gauges when it has any (the foot has none).</summary>
    public static List<Page> ForParts(Blueprint bp, IEnumerable<PartDefinition> parts, DateOnly? date = null)
    {
        var sheets = new List<SheetSpec>();
        foreach (var part in parts)
        {
            sheets.Add(PartSheetBuilder.Build(bp, part));
            if (GaugeSheetBuilder.Gauges(bp, part).Count > 0) sheets.Add(GaugeSheetBuilder.Build(bp, part));
        }
        return SheetComposer.Compose(sheets, bp.Print, Info(bp, date ?? DateOnly.FromDateTime(DateTime.Now)));
    }

    public static DocumentInfo Info(Blueprint bp, DateOnly date)
    {
        var p = bp.Params;
        string scale = p.ScalePreset == "custom" ? "任意" : p.ScalePreset;
        string text = string.Create(CultureInfo.InvariantCulture, $"{scale}・全高 {p.TotalHeight:0.#} mm・{p.HeadsTall:0.##} 頭身");
        return new DocumentInfo(bp.Meta.Name, text, date);
    }
}
