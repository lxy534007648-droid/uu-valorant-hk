using System.Drawing;

partial class UUControl
{
    // Diff reads only the red channel of these four patches. Invert the
    // per-patch normalization instead of shipping a captured desktop image.
    static Bitmap BuildReference()
    {
        InitTags();
        var panel = new Bitmap(720, 520, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        RestorePatch(panel, "game", 46, 254);
        RestorePatch(panel, "zone", 46, 143);
        RestorePatch(panel, "tab", 65, 254);
        RestorePatch(panel, "search", 59, 183);
        return panel;
    }

    static void RestorePatch(Bitmap panel, string key, int lo, int hi)
    {
        var t = symbols[key];
        for (int j = 0; j < t.h; j++)
            for (int i = 0; i < t.w; i++)
            {
                int value = lo + (t.data[j * t.w + i] * (hi - lo) + 127) / 255;
                panel.SetPixel(t.x + i, t.y + j, Color.FromArgb(value, value, value));
            }
    }
}
