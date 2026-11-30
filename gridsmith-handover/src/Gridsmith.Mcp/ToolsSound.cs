using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gridsmith.Mcp;

// Phase 12: procedural sound. Claude cannot listen, so these return measures, problems, a waveform and a spectrogram; the user listens in the app.
public sealed partial class GridsmithTools
{
    [McpServerTool(Name = "list_sound_ops", ReadOnly = true), Description("Lists every sound operation (sources like osc, noise, fm, modal; filters; effects like reverb and delay; structure like scatter and call) with an example step, the struck materials (stone, wood, metal...) and notes on how a sound recipe works. Call this before writing a recipe. Example: {\"group\":\"Sources\"}")]
    public CallToolResult ListSoundOps(string? group = null) => Go("list_sound_ops", A(("group", group)));

    [McpServerTool(Name = "list_sound_recipes", ReadOnly = true), Description("Lists the starter sounds (birdsong, wind, rain, footsteps, pickaxe on rock, UI clicks...) and the project's own, each with its kind, length and parameters (name, type, default, range). Start here: most requests are a starter sound with different parameters. Example: {\"query\":\"bird\"}")]
    public CallToolResult ListSoundRecipes(string? query = null) => Go("list_sound_recipes", A(("query", query)));

    [McpServerTool(Name = "save_sound"), Description("Saves a sound into the project: either a copy of a starter or project sound (from) or your own recipe (recipe, format sound/1, see list_sound_ops). seed and params are baked in as the new defaults, id names the copy. A trial render checks the recipe, and the result has the measures, problems and a spectrogram. Example: {\"from\":\"birdsong\",\"id\":\"forest_birds\",\"params\":{\"calls\":16,\"air\":-30},\"seed\":4}")]
    public CallToolResult SaveSound([Description("Starter or project sound to copy")] string? from = null, [Description("A sound/1 recipe object")] JsonElement? recipe = null, string? id = null, double? seed = null, JsonElement? @params = null, [Description("sfx, ambience, ui or stinger")] string? category = null, bool? overwrite = null)
        => Go("save_sound", A(("from", from), ("recipe", recipe), ("id", id), ("seed", seed), ("params", @params), ("category", category), ("overwrite", overwrite)));

    [McpServerTool(Name = "render_sound", ReadOnly = true), Description("Renders a sound without saving it, so you can try parameters and seeds. Returns, per variant, measured level, length, tone, onsets, loop seam and a list of problems (clipping, click at the loop join, too quiet...), plus a waveform and spectrogram image. You cannot hear it: judge by these and tell the user to listen (play_sound). Example: {\"id\":\"mine_rock\",\"params\":{\"material\":\"metal\"},\"count\":4}")]
    public CallToolResult RenderSound(string? id = null, JsonElement? recipe = null, double? seed = null, JsonElement? @params = null, int? count = null, [Description("both, waveform or spectrogram")] string? view = null)
        => Go("render_sound", A(("id", id), ("recipe", recipe), ("seed", seed), ("params", @params), ("count", count), ("view", view)));

    [McpServerTool(Name = "set_sound_parameters"), Description("Changes a saved sound without redrawing it: params (the sound's own parameters, see list_sound_recipes), seed (a different roll of the dice), category, volume and pitchJitter (what the game applies), and hand adjustments gainDb, trimStartMs, trimEndMs that survive regeneration. Example: {\"id\":\"mine_rock\",\"params\":{\"debris\":16},\"gainDb\":-2}")]
    public CallToolResult SetSoundParameters(string id, JsonElement? @params = null, double? seed = null, string? category = null, double? volume = null, double? pitchJitter = null, double? gainDb = null, double? trimStartMs = null, double? trimEndMs = null)
        => Go("set_sound_parameters", A(("id", id), ("params", @params), ("seed", seed), ("category", category), ("volume", volume), ("pitchJitter", pitchJitter), ("gainDb", gainDb), ("trimStartMs", trimStartMs), ("trimEndMs", trimEndMs)));

    [McpServerTool(Name = "set_sound_style"), Description("The project-wide sound style that every sound reads: profile (free 44.1 kHz, snes 32 kHz, megadrive 22.05 kHz 12-bit), brightness -1 to 1, grit 0 to 1 (bit-crush), room 0 to 1 (reverb amount; 0.5 leaves recipes as written). previewId reports a sound under the new style. Example: {\"profile\":\"snes\",\"grit\":0.2,\"previewId\":\"mine_rock\"}")]
    public CallToolResult SetSoundStyle(string? profile = null, double? brightness = null, double? grit = null, double? room = null, string? previewId = null)
        => Go("set_sound_style", A(("profile", profile), ("brightness", brightness), ("grit", grit), ("room", room), ("previewId", previewId)));

    [McpServerTool(Name = "set_sound_loop"), Description("Sets how a loop or ambience sound joins its end to its start: wrap (events and effects wrap round the end, so the seam is continuous by construction), crossfade (the tail is faded into the head, crossfadeMs 5 to 4000) or none. Returns the seam measure. Example: {\"id\":\"forest_birds\",\"mode\":\"crossfade\",\"crossfadeMs\":400}")]
    public CallToolResult SetSoundLoop(string id, [Description("none, wrap or crossfade")] string mode, int? crossfadeMs = null) => Go("set_sound_loop", A(("id", id), ("mode", mode), ("crossfadeMs", crossfadeMs)));

    [McpServerTool(Name = "preview_sound", ReadOnly = true), Description("A picture of a sound: waveform (with dB lines) and a log-frequency spectrogram, with time and frequency labels. from and to (seconds) zoom in, e.g. to inspect a loop seam or one impact. Example: {\"id\":\"forest_birds\",\"from\":11,\"to\":12,\"view\":\"waveform\"}")]
    public CallToolResult PreviewSound(string? id = null, JsonElement? recipe = null, int? variant = null, [Description("both, waveform or spectrogram")] string? view = null, double? from = null, double? to = null, double? seed = null, JsonElement? @params = null)
        => Go("preview_sound", A(("id", id), ("recipe", recipe), ("variant", variant), ("view", view), ("from", from), ("to", to), ("seed", seed), ("params", @params)));

    [McpServerTool(Name = "analyze_sound", ReadOnly = true), Description("Measures a sound: length, peak and RMS level in dB, crest factor, clipping, DC offset, spectral centroid over time, onset times, share of energy in four bands, tail level, loop seam ratio, and problems. Example: {\"id\":\"mine_rock\",\"variant\":0}")]
    public CallToolResult AnalyzeSound(string? id = null, JsonElement? recipe = null, int? variant = null, double? seed = null, JsonElement? @params = null)
        => Go("analyze_sound", A(("id", id), ("recipe", recipe), ("variant", variant), ("seed", seed), ("params", @params)));

    [McpServerTool(Name = "check_sound", ReadOnly = true), Description("Checks saved sounds (or the ids given) for measured problems: silent, clipping, DC offset, too loud or quiet for the category, click at a loop seam, abrupt end, too long. Returns id, variant, check name and detail for each. Example: {}")]
    public CallToolResult CheckSound(string[]? ids = null) => Go("check_sound", A(("ids", ids)));

    [McpServerTool(Name = "compare_sounds", ReadOnly = true), Description("Two sounds side by side: measures for each, the differences (louder, brighter, longer, more onsets) and both spectrograms. a and b are sound ids or {id, variant}. Example: {\"a\":\"mine_rock\",\"b\":{\"id\":\"mine_rock\",\"variant\":2}}")]
    public CallToolResult CompareSounds(JsonElement a, JsonElement b) => Go("compare_sounds", A(("a", a), ("b", b)));

    [McpServerTool(Name = "play_sound", ReadOnly = true), Description("Plays a sound through the user's speakers if the Gridsmith app is open (headless, nothing plays and you are told). Use it after rendering so the user can judge by ear; loop true repeats it, stop true stops it. Example: {\"id\":\"forest_birds\",\"loop\":true}")]
    public CallToolResult PlaySound(string? id = null, int? variant = null, bool? loop = null, bool? stop = null) => Go("play_sound", A(("id", id), ("variant", variant), ("loop", loop), ("stop", stop)));
}
