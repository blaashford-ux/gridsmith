using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Audio;

/// <summary>Stores a sound in the project. A trial render first, so a recipe with a bad argument is refused with the step and field named.</summary>
public sealed class SaveSoundCommand(SoundFile sound, bool overwrite = false) : Command
{
    private SoundFile? _old;
    public override string Name => $"Save sound {sound.Id}";
    public override void Validate(Project p)
    {
        SoundEngine.Validate(sound);
        if (p.Sounds.ContainsKey(sound.Id) && !overwrite) throw new CommandException($"needs overwrite: sound '{sound.Id}' already exists in this project. Pass overwrite: true to replace it.");
        SoundEngine.Render(sound, p.SoundStyle, null, null, 0, p.FindSound);
    }
    public override void Apply(Project p) { p.Sounds.TryGetValue(sound.Id, out _old); p.Sounds[sound.Id] = sound; }
    public override void Undo(Project p) { if (_old == null) p.Sounds.Remove(sound.Id); else p.Sounds[sound.Id] = _old; }
}

public sealed class DeleteSoundCommand(string id) : Command
{
    private SoundFile? _old;
    public override string Name => $"Delete sound {id}";
    public override void Validate(Project p)
    {
        if (!p.Sounds.ContainsKey(id)) throw new CommandException($"id: sound '{id}' is not saved in this project (built-in sounds cannot be deleted).");
        var users = p.Sounds.Values.Where(s => s.Id != id && s.Steps.Any(st => st["sound"]?.GetValue<string>() == id)).Select(s => $"sound '{s.Id}'").ToList();
        if (users.Count > 0) throw new CommandException($"sound '{id}' is called by {string.Join(", ", users)}. Remove those first.");
    }
    public override void Apply(Project p) { _old = p.Sounds[id]; p.Sounds.Remove(id); }
    public override void Undo(Project p) => p.Sounds[id] = _old!;
}

/// <summary>Changes the stored seed, parameter values, loop settings, category, volume or hand adjustments of a saved sound. Re-rendering keeps the hand adjustments.</summary>
public sealed class EditSoundCommand(string id, Action<SoundFile> change, string name = "Edit sound") : Command
{
    private byte[]? _old;
    public override string Name => $"{name} {id}";
    private static SoundFile Copy(SoundFile s) => SoundJson.Clone(s);
    public override void Validate(Project p)
    {
        if (!p.Sounds.TryGetValue(id, out var s)) throw new CommandException($"id: sound '{id}' is not saved in this project. Save it first with save_sound.");
        var c = Copy(s); change(c); SoundEngine.Validate(c);
        SoundEngine.Render(c, p.SoundStyle, null, null, 0, p.FindSound);
    }
    public override void Apply(Project p) { _old = SoundJson.ToBytes(p.Sounds[id]); var c = Copy(p.Sounds[id]); change(c); p.Sounds[id] = c; }
    public override void Undo(Project p) => p.Sounds[id] = SoundJson.Read(_old!);
}
