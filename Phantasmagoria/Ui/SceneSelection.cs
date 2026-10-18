namespace Phantasmagoria.Ui;

internal enum GizmoAction
{
    Move,
    Turn,
    Scale,
}

internal sealed class SceneSelection
{
    private readonly HashSet<Guid> chosen = [];
    private readonly HashSet<Guid> movable = [];
    private Guid? latest;
    private Guid? first;
    private int movableAsOf = -1;

    // The item chosen last. Choosing one this way lets go of any others.
    public Guid? Selected
    {
        get => latest;
        set => Select(value is { } id ? [id] : []);
    }

    // The item chosen first, which the others are aligned to.
    public Guid? First => first is { } id && chosen.Contains(id) ? first : latest;

    public IReadOnlySet<Guid> All => chosen;

    public bool IsSeveral => chosen.Count > 1;

    // While held, nothing changes what is selected: a placing preview runs the panels' own adding, which selects what it adds.
    public bool IsHeld { get; set; }

    // Counts every change of selection, so one drag of a selection is one undo step and the next selection's is another.
    public int Changes { get; private set; }

    // Hidden items stay in the scene and are only kept out of sight on this client while editing.
    public HashSet<Guid> Hidden { get; } = [];

    // Locked items stay as they are on this client: no edit made here changes them, and the gizmo leaves them be.
    public IReadOnlySet<Guid> Locked { get; private set; } = new HashSet<Guid>();

    // What the gizmo may move: the selection without what is locked.
    public IReadOnlySet<Guid> Movable
    {
        get
        {
            if (movableAsOf != Changes)
            {
                movableAsOf = Changes;
                movable.Clear();
                movable.UnionWith(chosen);
                movable.ExceptWith(Locked);
            }

            return movable;
        }
    }

    public void Lock(IReadOnlySet<Guid> locked)
    {
        Locked = locked;
        movableAsOf = -1;
    }

    public GizmoAction Action { get; set; } = GizmoAction.Move;

    public bool AlongWorldAxes { get; set; } = true;

    public bool GizmoShown { get; set; } = true;

    public void Handle(GizmoAction action) => (GizmoShown, Action) = (true, action);

    public void Select(IEnumerable<Guid> ids)
    {
        var wanted = ids.ToArray();
        if (IsHeld || chosen.SetEquals(wanted))
        {
            return;
        }

        chosen.Clear();
        chosen.UnionWith(wanted);
        latest = wanted.Length > 0 ? wanted[^1] : null;
        first = wanted.Length > 0 ? wanted[0] : null;
        Changes++;
    }

    public void Toggle(Guid id)
    {
        if (chosen.Remove(id))
        {
            latest = latest == id ? chosen.Cast<Guid?>().FirstOrDefault() : latest;
        }
        else
        {
            first = chosen.Count == 0 ? id : first;
            chosen.Add(id);
            latest = id;
        }

        Changes++;
    }

    public void Forget(Func<Guid, bool> isGone)
    {
        Hidden.RemoveWhere(id => isGone(id));
        if (chosen.RemoveWhere(id => isGone(id)) > 0)
        {
            latest = latest is { } id && chosen.Contains(id) ? latest : chosen.Cast<Guid?>().FirstOrDefault();
            Changes++;
        }
    }
}
