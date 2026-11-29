using Gridsmith.Core.Conversion;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Documents;

/// <summary>Flattens a document frame to RGBA. Integer maths only, so output is identical everywhere.</summary>
public static class Compositor
{
    /// <summary>Pass the project to show live conversion layers.</summary>
    public static byte[] Render(Document doc, int frame, Theme theme, IReadOnlyCollection<string>? only = null, Project? project = null)
    {
        int w = doc.Width, h = doc.Height;
        var outp = new byte[w * h * 4];
        var palette = new Rgb[doc.Def.Palette.Count + 1];
        for (int i = 0; i < doc.Def.Palette.Count; i++) palette[i + 1] = theme.Resolve(doc.Def.Palette[i]);

        foreach (var layer in doc.Def.Layers)
        {
            if (only != null && !only.Contains(layer.Id)) continue;
            if (layer.Type == "group" || !IsShown(doc, layer)) continue;
            if (layer.Type == "conversion")
            {
                if (project == null) continue;
                var cel = ToCel(doc, project.GetConversion(doc, layer), theme, out var derived);
                RenderCel(doc, layer, cel, derived, outp);
                continue;
            }
            if (layer.Type == "recipe")
            {
                if (project == null) continue;
                var rc = ToCel(doc, project.GetRecipeLayer(doc, layer, frame), theme, out var rpal);
                RenderCel(doc, layer, rc, rpal, outp);
                continue;
            }
            var c = doc.GetCel(layer.Id, frame);
            if (c != null) RenderCel(doc, layer, c, palette, outp);
        }
        return outp;
    }

    /// <summary>Maps conversion output (theme colour ids) onto a throwaway cel with its own palette.</summary>
    public static Cel ToCel(Document doc, ConversionOutput o, Theme theme, out Rgb[] palette)
    {
        var ids = new List<string>(); var cel = new Cel(doc.Width, doc.Height);
        for (int y = 0; y < Math.Min(o.H, doc.Height); y++)
            for (int x = 0; x < Math.Min(o.W, doc.Width); x++)
            {
                var c = o.Colors[y * o.W + x]; if (c == null) continue;
                int i = ids.IndexOf(c); if (i < 0) { ids.Add(c); i = ids.Count - 1; }
                cel.Pixels[y * doc.Width + x] = (byte)Math.Min(255, i + 1);
            }
        palette = new Rgb[Math.Max(ids.Count, 255) + 1];
        for (int i = 0; i < ids.Count; i++) palette[i + 1] = theme.Resolve(ids[i]);
        return cel;
    }

    private static void RenderCel(Document doc, LayerDef layer, Cel cel, Rgb[] palette, byte[] outp)
    {
        int w = doc.Width, h = doc.Height;
        int a = (int)Math.Round(layer.EffectiveOpacity * 255.0, MidpointRounding.AwayFromZero);
        if (a <= 0) return;
        for (int i = 0; i < w * h; i++)
        {
            byte idx = cel.Pixels[i];
            if (idx == 0) continue;
            var c = palette[idx];
            int o = i * 4;
            int da = outp[o + 3];
            if (a == 255 || da == 0)
            {
                outp[o] = c.R; outp[o + 1] = c.G; outp[o + 2] = c.B; outp[o + 3] = (byte)(a == 255 ? 255 : a);
            }
            else
            {
                int outA = a + (da * (255 - a) + 127) / 255;
                int Mix(int s, int d) => (s * a * 255 + d * da * (255 - a) + (outA * 255) / 2) / (outA * 255);
                outp[o] = (byte)Mix(c.R, outp[o]); outp[o + 1] = (byte)Mix(c.G, outp[o + 1]); outp[o + 2] = (byte)Mix(c.B, outp[o + 2]);
                outp[o + 3] = (byte)outA;
            }
        }
    }

    private static bool IsShown(Document doc, LayerDef layer)
    {
        for (var l = layer; l != null; l = l.Parent == null ? null : doc.FindLayer(l.Parent))
            if (!l.IsVisible) return false;
        return true;
    }
}
