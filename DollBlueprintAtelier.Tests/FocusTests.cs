using DollBlueprintAtelier.Drawing;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;

namespace DollBlueprintAtelier.Tests;

public class FocusTests
{
    private static EditorSession NewSession() => new(BlueprintGenerator.Create(420, 6.5));

    [Fact]
    public void Focusing_a_part_locks_the_others_but_keeps_them_in_view()
    {
        var s = NewSession();
        s.FocusPart("head");
        Assert.Equal("head", s.FocusedPart);
        Assert.Empty(s.HiddenParts);
        Assert.Equal(PartCatalog.All.Count - 1, s.LockedParts.Count);
        Assert.DoesNotContain("head", s.LockedParts);
        Assert.Contains(s.Scene.Handles, h => h.ContourId?.StartsWith("head.") == true);
        Assert.DoesNotContain(s.Scene.Handles, h => h.ContourId?.StartsWith("chest.") == true);
        Assert.Contains(s.Scene.Handles, h => h.Kind == HandleKind.EyeCenter);
        // The others are drawn faint
        Assert.Contains(s.Scene.Items.OfType<PathItem>(), p => p.Stroke?.Color == EditorScene.LockedColor);
        // Reference lines and joints belong to no part: still editable
        Assert.Contains(s.Scene.Handles, h => h.Kind == HandleKind.Landmark);
    }

    [Fact]
    public void Clicking_a_joint_while_focused_tells_the_panel_at_once()
    {
        // Pressing on a point without moving it must update 「選択中」 right away (it used to wait for a move)
        var s = NewSession();
        s.FocusPart("head");
        var joint = s.Scene.Handles.First(h => h.Kind == HandleKind.JointCenter);
        int changed = 0;
        s.Changed += (_, _) => changed++;
        s.BeginDrag(joint);
        s.EndDrag();
        Assert.True(changed > 0);
        Assert.StartsWith("関節：", s.SelectedTitle());
    }

    [Fact]
    public void Leaving_the_focus_brings_back_the_earlier_show_and_edit_settings()
    {
        var s = NewSession();
        s.SetPartVisible("upperarm", false);
        s.SetPartEditable("chest", false);
        s.FocusPart("hand");
        s.FocusPart("foot"); // switching focus keeps the settings from before the first one
        Assert.Equal("foot", s.FocusedPart);
        s.ExitFocus();
        Assert.Null(s.FocusedPart);
        Assert.Equal(new[] { "upperarm" }, s.HiddenParts);
        Assert.Equal(new[] { "chest" }, s.LockedParts);
    }

    [Fact]
    public void Focus_zooms_to_the_part_the_hand_to_its_palm_and_the_foot_with_its_sole()
    {
        var s = NewSession();
        var all = s.Scene.Bounds;
        var head = s.Scene.PartBounds(s.Blueprint, PartCatalog.Head);
        Assert.True(head.Height < all.Height / 3);
        var hand = s.Scene.PartBounds(s.Blueprint, PartCatalog.Hand);
        Assert.True(hand.X > s.Scene.SideShift / 2, "the hand's side view (the palm) only");
        var foot = s.Scene.PartBounds(s.Blueprint, PartCatalog.Foot);
        Assert.True(foot.Bottom > s.Scene.SoleCenterY, "the sole view below the side view is included");
    }

    [Fact]
    public void The_sole_view_alone_can_be_zoomed_to()
    {
        var s = NewSession();
        var sole = s.Scene.SoleViewBounds(s.Blueprint);
        Assert.NotNull(sole);
        var foot = s.Scene.PartBounds(s.Blueprint, PartCatalog.Foot);
        Assert.True(sole.Value.Y > foot.Y, "without the side view's foot above it");
        Assert.True(sole.Value.Y < s.Scene.SoleCenterY && sole.Value.Bottom > s.Scene.SoleCenterY);
        Assert.True(sole.Value.Width > sole.Value.Height, "the sole lies along the foot, toes to the side");
    }
}
