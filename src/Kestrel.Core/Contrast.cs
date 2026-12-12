namespace Kestrel.Core;

/// <summary>WCAG 2.x relative luminance and contrast ratio, used to check the palette in tests.</summary>
public static class Contrast
{
    public static double Ratio(uint rgbA, uint rgbB)
    {
        double a = Luminance(rgbA), b = Luminance(rgbB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    static double Luminance(uint rgb)
    {
        static double Ch(uint v)
        {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Ch((rgb >> 16) & 0xFF) + 0.7152 * Ch((rgb >> 8) & 0xFF) + 0.0722 * Ch(rgb & 0xFF);
    }
}
