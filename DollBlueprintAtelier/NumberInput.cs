using System.Globalization;
using System.Text;

namespace DollBlueprintAtelier;

/// <summary>
/// Reading a number typed into a box, the same in every window: full-width digits and signs (１２．５, －３) as typed with
/// the Japanese IME on, and a comma for the decimal point.
/// </summary>
internal static class NumberInput
{
    public static bool TryParse(string text, out double value) =>
        double.TryParse(text.Normalize(NormalizationForm.FormKC).Trim().Replace(',', '.'),
            NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
