using System.Xml.Linq;
using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Tests;

public class SvgTextTests
{
    [Fact]
    public void Characters_XML_does_not_allow_are_left_out_so_the_svg_stays_readable()
    {
        var page = new Page(210, 297);
        page.Items.Add(new TextItem(new Geometry.Vec2(10, 10), "設計\u0001名\uD800前 🎀 <&>", 3));
        string svg = SvgWriter.Write(page);
        var doc = XDocument.Parse(svg); // throws on a character XML does not allow
        Assert.Contains("設計名前 🎀 <&>", doc.Root!.Value);
    }

    [Fact]
    public void Ordinary_text_is_kept_as_it_is()
    {
        const string text = "頭（正面）　Ａ４ 🎀";
        Assert.Same(text, SvgWriter.XmlChars(text));
    }
}
