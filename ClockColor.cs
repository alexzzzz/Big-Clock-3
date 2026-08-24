using Android.Graphics;

namespace BigClock;

/// <summary>
/// Утилита HSL-цвета для Big Clock (ADR-0002).
/// S фиксирован 100%, H 0-360°, L 10-100% (0.10-1.0).
/// </summary>
internal static class ClockColor
{
    public const string PrefsName = "bigclock";
    public const string KeyH = "color_h";
    public const string KeyL = "color_l";
    public const float DefaultH = 0f;
    public const float DefaultL = 1.0f; // белый #FFFFFF
    public const float MinL = 0.10f;
    public const float MaxL = 1.0f;
    public const float FixedS = 1.0f;

    /// <summary>
    /// HSL (H 0-360, S 0-1, L 0-1) → Android Color int (ARGB 255).
    /// При L=1.0 возвращает белый независимо от H, при S=1.0 — чистые тона.
    /// </summary>
    public static Color HslToColor(float h, float s, float l)
    {
        h = h % 360f;
        if (h < 0) h += 360f;
        s = Math.Clamp(s, 0f, 1f);
        l = Math.Clamp(l, 0f, 1f);

        float c = (1f - Math.Abs(2f * l - 1f)) * s;
        float hPrime = h / 60f;
        float x = c * (1f - Math.Abs(hPrime % 2f - 1f));

        float r1 = 0, g1 = 0, b1 = 0;
        if (hPrime < 1) { r1 = c; g1 = x; }
        else if (hPrime < 2) { r1 = x; g1 = c; }
        else if (hPrime < 3) { g1 = c; b1 = x; }
        else if (hPrime < 4) { g1 = x; b1 = c; }
        else if (hPrime < 5) { r1 = x; b1 = c; }
        else { r1 = c; b1 = x; }

        float m = l - c / 2f;
        int r = (int)Math.Round((r1 + m) * 255f);
        int g = (int)Math.Round((g1 + m) * 255f);
        int b = (int)Math.Round((b1 + m) * 255f);
        r = Math.Clamp(r, 0, 255);
        g = Math.Clamp(g, 0, 255);
        b = Math.Clamp(b, 0, 255);
        return new Color(r, g, b);
    }

    public static Color FromHL(float h, float l) => HslToColor(h, FixedS, l);

    public static float MapHue(float h0, float dx, float width)
    {
        if (width <= 0) return h0;
        float h = h0 + dx / width * 360f;
        h %= 360f;
        if (h < 0) h += 360f;
        return h;
    }

    public static float MapLightness(float l0, float dy, float height)
    {
        if (height <= 0) return l0;
        // Вверх — ярче: dy отрицательный → L растёт
        float range = MaxL - MinL; // 0.90
        float l = l0 - dy / height * range;
        return Math.Clamp(l, MinL, MaxL);
    }
}
