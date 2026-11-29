using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Projects;

/// <summary>
/// An open project on disk: the project, its command bus, a lock, autosave, crash recovery and checkpoints.
/// Hidden working files live in .gridsmith/ (git-ignored).
/// </summary>
public sealed class ProjectSession : IDisposable
{
    public string Folder { get; }
    public CommandBus Bus { get; private set; }
    public Project Project => Bus.Project;
    public bool Dirty { get; private set; }
    /// <summary>True when the last session ended without saving or closing cleanly and left autosaved work behind.</summary>
    public bool RecoveryAvailable { get; private set; }

    private FileStream? _lock;
    private string Hidden => Path.Combine(Folder, ".gridsmith");
    private string AutosaveDir => Path.Combine(Hidden, "autosave");
    private string CheckpointDir => Path.Combine(Hidden, "checkpoints");

    private ProjectSession(string folder, Project project)
    {
        Folder = Path.GetFullPath(folder);
        Bus = new CommandBus(project);
        Bus.Changed += _ => Dirty = true;
    }

    // ---------- create / open ----------

    public static ProjectSession CreateNew(string folder, Project project)
    {
        if (File.Exists(Path.Combine(folder, "project.json"))) throw new CommandException($"folder: '{folder}' already holds a project.");
        var s = new ProjectSession(folder, project);
        s.AcquireLock();
        project.SaveTo(s.Folder);
        s.Dirty = false;
        return s;
    }

    public static ProjectSession Open(string folder)
    {
        var project = Project.LoadFolder(folder);
        var s = new ProjectSession(folder, project);
        s.AcquireLock();
        s.RecoveryAvailable = File.Exists(Path.Combine(s.AutosaveDir, "autosave.json"));
        return s;
    }

    private void AcquireLock()
    {
        Directory.CreateDirectory(Hidden);
        try
        {
            _lock = new FileStream(Path.Combine(Hidden, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            using var w = new StreamWriter(_lock, leaveOpen: true);
            w.Write($"pid {Environment.ProcessId}");
        }
        catch (IOException)
        {
            throw new CommandException($"project '{Folder}' is already open in another Gridsmith window or process.");
        }
    }

    // ---------- commands ----------

    public void Execute(Command c)
    {
        if (Project.Info.Profile.Enforce != "block") { Bus.Execute(c); return; }
        // Block mode: a change that adds a breach of the hardware profile is refused and undone.
        int before = Validator.Validate(Project).Count;
        Bus.Execute(c);
        var after = Validator.Validate(Project);
        if (after.Count > before)
        {
            Bus.Undo(); Bus.DropRedo();
            throw new CommandException($"profile violation: {after[^1].Message} (the {Project.Info.Profile.Id} profile is set to block; change profile.enforce to warn to allow it).");
        }
    }
    public bool Undo() => Bus.Undo();
    public bool Redo() => Bus.Redo();

    // ---------- save ----------

    public void Save()
    {
        Project.SaveTo(Folder);
        Dirty = false;
        ClearAutosave();
    }

    // ---------- autosave and recovery ----------

    /// <summary>Writes the current state to .gridsmith/autosave if there is unsaved work. Call on a timer.</summary>
    public bool Autosave()
    {
        if (!Dirty) return false;
        var files = Project.Serialize();
        if (Directory.Exists(AutosaveDir)) Directory.Delete(AutosaveDir, true);
        foreach (var (rel, bytes) in files) GsJson.WriteAtomic(Path.Combine(AutosaveDir, rel), bytes);
        // Marker last: a half-written autosave is never offered.
        GsJson.WriteAtomic(Path.Combine(AutosaveDir, "autosave.json"), GsJson.ToBytes(new AutosaveMarker { Utc = DateTime.UtcNow.ToString("o") }));
        return true;
    }

    public void ClearAutosave() { if (Directory.Exists(AutosaveDir)) Directory.Delete(AutosaveDir, true); RecoveryAvailable = false; }

    /// <summary>Loads the autosaved state in place of the saved one. Marks the project unsaved.</summary>
    public void Recover()
    {
        if (!RecoveryAvailable) throw new CommandException("recovery: there is no autosave to recover.");
        var p = Project.LoadFolder(AutosaveDir);
        Bus.ReplaceProject(p, "Recover from autosave");
        RecoveryAvailable = false;
        Dirty = true;
    }

    public void DiscardRecovery() => ClearAutosave();

    // ---------- checkpoints ----------

    public IReadOnlyList<string> Checkpoints() =>
        Directory.Exists(CheckpointDir)
            ? Directory.EnumerateDirectories(CheckpointDir).Select(d => Path.GetFileName(d)).OrderBy(s => s, StringComparer.Ordinal).ToList()
            : [];

    public void Checkpoint(string name)
    {
        Ids.Require(name, "name");
        string dir = Path.Combine(CheckpointDir, name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        foreach (var (rel, bytes) in Project.Serialize()) GsJson.WriteAtomic(Path.Combine(dir, rel), bytes);
    }

    public void RestoreCheckpoint(string name)
    {
        string dir = Path.Combine(CheckpointDir, name);
        if (!Directory.Exists(dir)) throw new CommandException($"name: no checkpoint '{name}'. Known: {string.Join(", ", Checkpoints())}");
        Bus.ReplaceProject(Project.LoadFolder(dir), $"Restore checkpoint {name}");
        Dirty = true;
    }

    public void Dispose()
    {
        ClearAutosave(); // clean close: nothing to recover
        _lock?.Dispose(); _lock = null;
    }

    private sealed class AutosaveMarker { public string Format { get; set; } = "autosave/1"; public string Utc { get; set; } = ""; }
}

public static class PngExport
{
    /// <summary>Flattens one frame to an RGBA PNG at an integer scale.</summary>
    public static byte[] RenderFrame(Project p, Document doc, int frame, int scale = 1)
    {
        if (scale < 1 || scale > 64) throw new CommandException($"scale: {scale} must be 1 to 64.");
        if (frame < 0 || frame >= doc.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {doc.FrameCount - 1}.");
        var rgba = Compositor.Render(doc, frame, p.Theme, null, p);
        int w = doc.Width, h = doc.Height;
        if (scale == 1) return Png.WriteRgba(w, h, rgba);
        var big = new byte[w * scale * h * scale * 4];
        for (int y = 0; y < h * scale; y++)
            for (int x = 0; x < w * scale; x++)
                Buffer.BlockCopy(rgba, ((y / scale) * w + x / scale) * 4, big, (y * w * scale + x) * 4, 4);
        return Png.WriteRgba(w * scale, h * scale, big);
    }
}
