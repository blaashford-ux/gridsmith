using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

/// <summary>Export presets for other engines. Each is a sprite sheet PNG plus the data that engine needs to use it.</summary>
public static class Presets
{
    public static readonly string[] Names = ["web", "godot", "unity"];

    /// <summary>The files of a preset, named after the asset. The sheet is the same as the Aseprite-style export, so tags become animations in every engine.</summary>
    public static List<(string Name, byte[] Bytes)> Build(Project p, Document d, string preset, string? resPath = null)
    {
        if (!Names.Contains(preset)) throw new CommandException($"preset: '{preset}' must be one of {string.Join(", ", Names)}.");
        var sheet = SpriteSheet.Build(p, d, new SheetOptions { ImageName = d.Id + ".png" }); var files = new List<(string, byte[])> { (d.Id + ".png", sheet.Png) };
        var frames = sheet.Json["frames"]!.AsArray(); var tags = sheet.Json["meta"]!["frameTags"]!.AsArray();
        var anims = tags.Count > 0 ? tags.Select(t => (Name: t!["name"]!.GetValue<string>(), From: t["from"]!.GetValue<int>(), To: t["to"]!.GetValue<int>())).ToList() : [(Name: "default", From: 0, To: frames.Count - 1)];
        string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        switch (preset)
        {
            case "web":
                files.Add((d.Id + ".json", GsJson.NodeToBytes(sheet.Json)));
                files.Add((d.Id + ".html", Encoding.UTF8.GetBytes(WebPage(d.Id, d.Width, d.Height))));
                break;
            case "godot":
            {
                // Godot 4 SpriteFrames: an AtlasTexture per frame, an animation per tag with its speed (frames per second) and loop flag
                string res = (resPath ?? "res://").TrimEnd('/') + "/"; var sb = new StringBuilder();
                sb.Append($"[gd_resource type=\"SpriteFrames\" load_steps={frames.Count + 2} format=3]\n\n[ext_resource type=\"Texture2D\" path=\"{res}{d.Id}.png\" id=\"1\"]\n\n");
                for (int i = 0; i < frames.Count; i++) { var fr = frames[i]!["frame"]!; sb.Append($"[sub_resource type=\"AtlasTexture\" id=\"f{i}\"]\natlas = ExtResource(\"1\")\nregion = Rect2({fr["x"]}, {fr["y"]}, {fr["w"]}, {fr["h"]})\n\n"); }
                sb.Append("[resource]\nanimations = [");
                sb.Append(string.Join(", ", anims.Select(a =>
                {
                    var ms = Enumerable.Range(a.From, a.To - a.From + 1).Select(i => frames[i]!["duration"]!.GetValue<int>()).ToList(); double avg = ms.Average(); bool loop = !(a.Name.StartsWith("battle_") && a.Name is "battle_attack" or "battle_skill" or "battle_defend" or "battle_hurt" or "battle_collapse" || a.Name.StartsWith("tool_use"));
                    return "{\n\"frames\": [" + string.Join(", ", ms.Select((m, k) => "{\n\"duration\": " + Num(m / avg) + ",\n\"texture\": SubResource(\"f" + (a.From + k) + "\")\n}")) + "],\n\"loop\": " + (loop ? "true" : "false") + ",\n\"name\": &\"" + a.Name + "\",\n\"speed\": " + Num(1000.0 / avg) + "\n}";
                })));
                sb.Append("]\n");
                files.Add((d.Id + ".tres", Encoding.UTF8.GetBytes(sb.ToString())));
                break;
            }
            case "unity":
            {
                // Unity's origin is the bottom left, so the rectangles are flipped; the editor script slices the texture from this file.
                int sh = sheet.Height; var sprites = new JsonArray(); var animations = new JsonArray();
                for (int i = 0; i < frames.Count; i++) { var fr = frames[i]!["frame"]!; sprites.Add(new JsonObject { ["name"] = $"{d.Id}_{i}", ["rect"] = new JsonObject { ["x"] = fr["x"]!.GetValue<int>(), ["y"] = sh - fr["y"]!.GetValue<int>() - fr["h"]!.GetValue<int>(), ["width"] = fr["w"]!.GetValue<int>(), ["height"] = fr["h"]!.GetValue<int>() }, ["pivot"] = new JsonObject { ["x"] = 0.5, ["y"] = 0.0 } }); }
                foreach (var a in anims) animations.Add(new JsonObject { ["name"] = a.Name, ["frames"] = new JsonArray(Enumerable.Range(a.From, a.To - a.From + 1).Select(i => (JsonNode?)$"{d.Id}_{i}").ToArray()), ["ms"] = new JsonArray(Enumerable.Range(a.From, a.To - a.From + 1).Select(i => (JsonNode?)frames[i]!["duration"]!.GetValue<int>()).ToArray()) });
                files.Add((d.Id + ".unity.json", GsJson.NodeToBytes(new JsonObject { ["texture"] = d.Id + ".png", ["pixelsPerUnit"] = 16, ["filterMode"] = "Point", ["sprites"] = sprites, ["animations"] = animations })));
                files.Add(("GridsmithSpriteImporter.cs", Encoding.UTF8.GetBytes(UnityScript)));
                break;
            }
        }
        return files;
    }

    private static string WebPage(string id, int w, int h) => $$"""
<!doctype html>
<meta charset="utf-8">
<title>{{id}}</title>
<style>body{background:#1b1b22;color:#ddd;font:14px sans-serif;margin:2em}canvas{image-rendering:pixelated;background:#444;border:1px solid #666}</style>
<h1>{{id}}</h1>
<p><select id="tag"></select> scale <select id="scale"><option>2</option><option selected>4</option><option>8</option></select></p>
<canvas id="c" width="{{w}}" height="{{h}}"></canvas>
<script>
// Plays the tags of {{id}}.json (Aseprite array layout) from {{id}}.png with plain canvas code. No library needed.
const img = new Image(); img.src = '{{id}}.png';
fetch('{{id}}.json').then(r => r.json()).then(data => {
  const c = document.getElementById('c'), x = c.getContext('2d'); x.imageSmoothingEnabled = false;
  const tags = data.meta.frameTags.length ? data.meta.frameTags : [{ name: 'default', from: 0, to: data.frames.length - 1 }];
  const sel = document.getElementById('tag'); tags.forEach(t => sel.add(new Option(t.name)));
  const sc = document.getElementById('scale'); sc.onchange = () => { c.style.width = c.width * sc.value + 'px'; c.style.height = c.height * sc.value + 'px'; }; sc.onchange();
  let i = 0, last = 0;
  function tick(now) {
    const t = tags.find(g => g.name === sel.value) || tags[0]; const n = t.to - t.from + 1; const f = data.frames[t.from + (i % n)];
    if (now - last >= f.duration) { last = now; i++; }
    const g = data.frames[t.from + (i % n)].frame; x.clearRect(0, 0, c.width, c.height); x.drawImage(img, g.x, g.y, g.w, g.h, 0, 0, c.width, c.height);
    requestAnimationFrame(tick);
  }
  img.onload = () => requestAnimationFrame(tick);
});
</script>
""";

    private const string UnityScript = """
// Put this file in an Editor folder. When a PNG with a matching <name>.unity.json beside it is imported, it is cut into the sprites the file lists.
// Generated by Gridsmith (MIT-0): use it freely.
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class GridsmithSpriteImporter : AssetPostprocessor
{
    [System.Serializable] class Rect2 { public int x, y, width, height; }
    [System.Serializable] class Vec2 { public float x, y; }
    [System.Serializable] class SpriteData { public string name; public Rect2 rect; public Vec2 pivot; }
    [System.Serializable] class Sheet { public string texture; public int pixelsPerUnit; public string filterMode; public SpriteData[] sprites; }

    void OnPreprocessTexture()
    {
        string json = Path.ChangeExtension(assetPath, ".unity.json");
        if (!File.Exists(json)) return;
        var sheet = JsonUtility.FromJson<Sheet>(File.ReadAllText(json));
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = sheet.pixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spritesheet = sheet.sprites.Select(s => new SpriteMetaData
        {
            name = s.name, rect = new Rect(s.rect.x, s.rect.y, s.rect.width, s.rect.height), pivot = new Vector2(s.pivot.x, s.pivot.y), alignment = (int)SpriteAlignment.Custom,
        }).ToArray();
    }
}
#endif
""";
}
