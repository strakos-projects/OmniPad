namespace OmniPad.Core.Model;

public enum SemanticColor
{
    Yellow,
    Green,
    Blue,
    Red,
    Purple,
    Orange,
    Pink,
    Gray
}

public static class SemanticColorHelper
{
    public static string ToCanonicalName(this SemanticColor color) => color switch
    {
        SemanticColor.Yellow => "yellow",
        SemanticColor.Green => "green",
        SemanticColor.Blue => "blue",
        SemanticColor.Red => "red",
        SemanticColor.Purple => "purple",
        SemanticColor.Orange => "orange",
        SemanticColor.Pink => "pink",
        SemanticColor.Gray => "gray",
        _ => "yellow"
    };

    public static string ToCzechLabel(this SemanticColor color) => color switch
    {
        SemanticColor.Yellow => "Žlutá (Klíčové)",
        SemanticColor.Green => "Zelená (Výhoda / Tip)",
        SemanticColor.Blue => "Modrá (Fakt / Termín)",
        SemanticColor.Red => "Červená (Pozor / Důležité)",
        SemanticColor.Purple => "Fialová (Otázka)",
        SemanticColor.Orange => "Oranžová",
        SemanticColor.Pink => "Růžová",
        SemanticColor.Gray => "Šedá",
        _ => "Žlutá"
    };

    public static SemanticColor? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim().ToLowerInvariant();
        if (normalized is "none" or "transparent" or "inherit" or "initial" or "unset")
            return null;

        return normalized switch
        {
            "yellow" or "amber" or "gold" => SemanticColor.Yellow,
            "green" or "lime" or "emerald" or "teal" or "mint" => SemanticColor.Green,
            "blue" or "cyan" or "sky" or "aqua" or "azure" or "navy" or "indigo" => SemanticColor.Blue,
            "red" or "crimson" or "rose" or "maroon" or "coral" => SemanticColor.Red,
            "purple" or "violet" or "magenta" or "lavender" => SemanticColor.Purple,
            "orange" or "peach" => SemanticColor.Orange,
            "pink" or "fuchsia" => SemanticColor.Pink,
            "gray" or "grey" or "silver" or "slate" or "muted" => SemanticColor.Gray,
            _ => ParseFromCssColor(normalized)
        };
    }

    private static SemanticColor? ParseFromCssColor(string value)
    {
        if (TryParseHex(value, out byte r, out byte g, out byte b) ||
            TryParseRgb(value, out r, out g, out b))
        {
            return MapRgbToSemantic(r, g, b);
        }

        return null;
    }

    private static bool TryParseHex(string value, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (!value.StartsWith('#'))
            return false;

        var hex = value[1..];
        if (hex.Length == 3)
        {
            if (TryHexDigit(hex[0], out int r0) &&
                TryHexDigit(hex[1], out int g0) &&
                TryHexDigit(hex[2], out int b0))
            {
                r = (byte)(r0 * 17);
                g = (byte)(g0 * 17);
                b = (byte)(b0 * 17);
                return true;
            }
            return false;
        }

        if (hex.Length is 6 or 8)
        {
            return byte.TryParse(hex.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, null, out r) &&
                   byte.TryParse(hex.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, null, out g) &&
                   byte.TryParse(hex.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, null, out b);
        }

        return false;
    }

    private static bool TryHexDigit(char c, out int value)
    {
        if (c is >= '0' and <= '9') { value = c - '0'; return true; }
        if (c is >= 'a' and <= 'f') { value = c - 'a' + 10; return true; }
        if (c is >= 'A' and <= 'F') { value = c - 'A' + 10; return true; }
        value = 0;
        return false;
    }

    private static bool TryParseRgb(string value, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (!value.StartsWith("rgb(", StringComparison.Ordinal) &&
            !value.StartsWith("rgba(", StringComparison.Ordinal))
            return false;

        int open = value.IndexOf('(');
        int close = value.LastIndexOf(')');
        if (open < 0 || close <= open)
            return false;

        var parts = value[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 3)
            return false;

        if (!byte.TryParse(parts[0], out r) ||
            !byte.TryParse(parts[1], out g) ||
            !byte.TryParse(parts[2], out b))
            return false;

        // Ignore nearly invisible rgba(..., 0)
        if (parts.Length >= 4 &&
            double.TryParse(parts[3], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double a) &&
            a < 0.05)
            return false;

        return true;
    }

    private static SemanticColor? MapRgbToSemantic(byte r, byte g, byte b)
    {
        // Ignore pure white / near-white and pure black / near-black default web colors
        if (r > 240 && g > 240 && b > 240) return null;
        if (r < 30 && g < 30 && b < 30) return null;

        double rf = r / 255.0;
        double gf = g / 255.0;
        double bf = b / 255.0;

        double max = Math.Max(rf, Math.Max(gf, bf));
        double min = Math.Min(rf, Math.Min(gf, bf));
        double delta = max - min;

        if (delta < 0.12)
            return SemanticColor.Gray;

        double hue;
        if (Math.Abs(max - rf) < 1e-6)
            hue = 60.0 * (((gf - bf) / delta) % 6.0);
        else if (Math.Abs(max - gf) < 1e-6)
            hue = 60.0 * (((bf - rf) / delta) + 2.0);
        else
            hue = 60.0 * (((rf - gf) / delta) + 4.0);

        if (hue < 0) hue += 360.0;

        return hue switch
        {
            < 18 or >= 340 => SemanticColor.Red,
            < 42 => SemanticColor.Orange,
            < 75 => SemanticColor.Yellow,
            < 165 => SemanticColor.Green,
            < 250 => SemanticColor.Blue,
            < 305 => SemanticColor.Purple,
            _ => SemanticColor.Pink
        };
    }
}
