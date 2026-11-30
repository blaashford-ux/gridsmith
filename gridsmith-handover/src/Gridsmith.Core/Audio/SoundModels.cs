using System.Text.Json.Nodes;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Recipes;
namespace Gridsmith.Core.Audio;

/// <summary>sounds/&lt;id&gt;.sound.json (sound/1). A declarative sound: ops on audio buses, a seed and parameters. Never code.</summary>
public sealed class SoundFile
{
    public string Format { get; set; } = "sound/1";
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    /// <summary>The DSP version this sound was written for. Changing how a sound is rendered means a new engine version, so old sounds do not change silently.</summary>
    public int Engine { get; set; } = SoundEngine.EngineVersion;
    public long Seed { get; set; }
    /// <summary>sfx, ambience, ui or stinger. Sets the loudness range check_sound uses and how the game groups it.</summary>
    public string Category { get; set; } = "sfx";
    /// <summary>Playback volume the loader applies, 0 to 1.</summary>
    public double? Volume { get; set; }
    /// <summary>Random pitch spread (semitones, plus or minus) the loader applies each time a one-shot plays.</summary>
    public double? PitchJitter { get; set; }
    /// <summary>True when the sound is meant to be a clear pitched note (a chime, a bird, a bubble). Without it check_sound warns about sounds that are one sustained pure tone, which usually read as a pipe, a bell or a glass.</summary>
    public bool? Tonal { get; set; }
    public OrderedDictionary<string, RecipeParam>? Params { get; set; }
    public SoundOutput Output { get; set; } = new();
    public SoundLoop? Loop { get; set; }
    /// <summary>Hand adjustments applied after rendering, so regenerating from the recipe never loses them.</summary>
    public SoundOverrides? Overrides { get; set; }
    public List<JsonObject> Steps { get; set; } = [];
}

public sealed class SoundOutput
{
    /// <summary>sfx (one sound), sfx_variants (Count different takes), loop (seamless, fixed Duration) or ambience (a bed plus scattered events, fixed Duration).</summary>
    public string Kind { get; set; } = "sfx";
    public int? Count { get; set; }
    /// <summary>Seconds. Required for loop and ambience. For sfx it is the room to render in (default 3); the tail is trimmed afterwards.</summary>
    public double? Duration { get; set; }
}

public sealed class SoundLoop
{
    /// <summary>none, wrap (events and effects wrap round the end, so the seam is continuous by construction) or crossfade (the tail is faded into the head).</summary>
    public string Mode { get; set; } = "wrap";
    public int? CrossfadeMs { get; set; }
}

public sealed class SoundOverrides
{
    public double? GainDb { get; set; }
    public double? TrimStartMs { get; set; }
    public double? TrimEndMs { get; set; }
}

/// <summary>The project-wide sound style, stored in project.json as "sound". Like the graphics style sheet, every sound reads it.</summary>
public sealed class SoundStyle
{
    /// <summary>free (44.1 kHz), snes (32 kHz) or megadrive (22.05 kHz, 12-bit steps).</summary>
    public string Profile { get; set; } = "free";
    /// <summary>-1 darker to 1 brighter: a gentle tilt above 4 kHz.</summary>
    public double? Brightness { get; set; }
    /// <summary>0 clean to 1 gritty: reduces bit depth.</summary>
    public double? Grit { get; set; }
    /// <summary>0 dry to 1 roomy: scales every reverb mix. 0.5 leaves recipes as written.</summary>
    public double? Room { get; set; }

    public static SoundStyle From(SoundStyle? s) => s ?? new SoundStyle();
    public static readonly string[] Profiles = ["free", "snes", "megadrive"];
    public int Rate => Profile switch { "snes" => 32000, "megadrive" => 22050, _ => 44100 };
    public int Bits => Profile == "megadrive" ? 12 : 16;
}

public static class SoundJson
{
    public static SoundFile Read(byte[] bytes, string what = "sound") => GsJson.Read<SoundFile>(bytes, "sound", 1, what);
    public static SoundFile Parse(string json) => Read(System.Text.Encoding.UTF8.GetBytes(json));
    public static byte[] ToBytes(SoundFile s) => GsJson.ToBytes(s);
    public static SoundFile Clone(SoundFile s) => Parse(System.Text.Encoding.UTF8.GetString(ToBytes(s)));
}

/// <summary>The result of rendering: mono float samples in [-1, 1], the rate, and anything worth telling the caller.</summary>
public sealed class SoundRender(float[] samples, int rate, List<string> warnings, bool looped)
{
    public float[] Samples { get; } = samples;
    public int Rate { get; } = rate;
    public List<string> Warnings { get; } = warnings;
    public bool Looped { get; } = looped;
    public double Seconds => (double)Samples.Length / Rate;
}
