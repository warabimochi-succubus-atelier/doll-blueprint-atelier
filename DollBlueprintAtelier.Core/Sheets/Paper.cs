using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Sheets;

public static class Paper
{
    /// <summary>Portrait size of a paper, mm.</summary>
    public static (double Width, double Height) PortraitSize(PaperKind kind) => kind switch
    {
        PaperKind.A3 => (297, 420),
        PaperKind.Letter => (215.9, 279.4),
        _ => (210, 297),
    };

    public static (double Width, double Height) Size(PaperKind kind, bool landscape)
    {
        var (w, h) = PortraitSize(kind);
        return landscape ? (h, w) : (w, h);
    }

    public static string Name(PaperKind kind) => kind switch
    {
        PaperKind.A3 => "A3",
        PaperKind.Letter => "Letter",
        _ => "A4",
    };
}
