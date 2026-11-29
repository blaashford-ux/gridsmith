using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>
/// One change to a project. Validate throws CommandException (naming the bad field and valid range) and must not change state.
/// Apply then Undo must restore byte-identical project state.
/// </summary>
public abstract class Command
{
    public abstract string Name { get; }
    public virtual string? DocumentId => null;
    public abstract void Validate(Project p);
    public abstract void Apply(Project p);
    public abstract void Undo(Project p);
}

public enum CommandEventKind { Do, Undo, Redo }
public sealed record CommandEvent(CommandEventKind Kind, string Name, string? DocumentId);

/// <summary>All of these succeed or none do, as one undo step.</summary>
public sealed class BatchCommand(string name, IReadOnlyList<Command> commands) : Command
{
    private int _applied;
    public override string Name => name;
    public IReadOnlyList<Command> Commands => commands;
    public override string? DocumentId => commands.Select(c => c.DocumentId).Distinct().Count() == 1 ? commands[0].DocumentId : null;
    public override void Validate(Project p)
    {
        if (commands.Count == 0) throw new CommandException("batch: contains no operations.");
    }
    public override void Apply(Project p)
    {
        _applied = 0;
        try
        {
            foreach (var c in commands) { c.Validate(p); c.Apply(p); p.Version++; _applied++; }
        }
        catch
        {
            for (int i = _applied - 1; i >= 0; i--) { commands[i].Undo(p); p.Version++; }
            _applied = 0;
            throw;
        }
    }
    public override void Undo(Project p)
    {
        for (int i = commands.Count - 1; i >= 0; i--) commands[i].Undo(p);
    }
}

/// <summary>The one command bus: validation, undo history and events. UI and MCP both go through this.</summary>
public sealed class CommandBus(Project project)
{
    private readonly List<Command> _done = [];
    private int _pos; // number of commands currently applied
    public Project Project { get; private set; } = project;
    public event Action<CommandEvent>? Changed;

    public int UndoCount => _pos;
    public int RedoCount => _done.Count - _pos;
    public IReadOnlyList<string> History => _done.Select(c => c.Name).ToList();
    public int HistoryPosition => _pos;

    public void Execute(Command cmd)
    {
        cmd.Validate(Project);
        cmd.Apply(Project);
        Project.Version++;
        if (_pos < _done.Count) _done.RemoveRange(_pos, _done.Count - _pos);
        _done.Add(cmd); _pos++;
        Changed?.Invoke(new CommandEvent(CommandEventKind.Do, cmd.Name, cmd.DocumentId));
    }

    public void ExecuteBatch(string name, IEnumerable<Command> cmds) => Execute(new BatchCommand(name, cmds.ToList()));

    /// <summary>Forget commands that were undone (used when a change was refused, so it cannot be redone).</summary>
    public void DropRedo() { if (_pos < _done.Count) _done.RemoveRange(_pos, _done.Count - _pos); }

    public bool Undo()
    {
        if (_pos == 0) return false;
        var c = _done[--_pos];
        c.Undo(Project);
        Project.Version++;
        Changed?.Invoke(new CommandEvent(CommandEventKind.Undo, c.Name, c.DocumentId));
        return true;
    }

    public bool Redo()
    {
        if (_pos >= _done.Count) return false;
        var c = _done[_pos];
        c.Apply(Project); _pos++; Project.Version++;
        Changed?.Invoke(new CommandEvent(CommandEventKind.Redo, c.Name, c.DocumentId));
        return true;
    }

    /// <summary>Replace the project wholesale (checkpoint restore, recovery). History is cleared.</summary>
    public void ReplaceProject(Project p, string reason)
    {
        p.Version = Project.Version + 1; Project = p; _done.Clear(); _pos = 0;
        Changed?.Invoke(new CommandEvent(CommandEventKind.Do, reason, null));
    }
}
