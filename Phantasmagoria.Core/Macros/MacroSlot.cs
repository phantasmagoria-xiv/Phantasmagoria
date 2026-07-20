namespace Phantasmagoria.Core.Macros;

// What one slot of the game's macro window holds, as far as the player needs to recognise it.
public readonly record struct MacroSlot(string Name, string FirstLine)
{
    public static readonly MacroSlot Free = new(string.Empty, string.Empty);

    public bool IsUsed => Name.Length > 0 || FirstLine.Length > 0;

    public string Summary(int number) => IsUsed
        ? FirstLine.Length > 0 ? $"No. {number:00}: {ShownName}\n{FirstLine}" : $"No. {number:00}: {ShownName}"
        : $"No. {number:00}: free";

    public string ReplaceQuestion(int number) => FirstLine.Length > 0
        ? $"No. {number:00} already holds {ShownName}, which begins:\n{FirstLine}\n\nIf you replace it, you can't undo that."
        : $"No. {number:00} already holds {ShownName}.\n\nIf you replace it, you can't undo that.";

    public static int FirstFree(IReadOnlyList<MacroSlot> slots)
    {
        for (var index = 0; index < slots.Count; index++)
        {
            if (!slots[index].IsUsed)
            {
                return index;
            }
        }

        return -1;
    }

    private string ShownName => Name.Length > 0 ? $"\"{Name}\"" : "a macro with no name";
}
