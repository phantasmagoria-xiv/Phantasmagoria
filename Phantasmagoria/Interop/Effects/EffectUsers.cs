using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Effects;
using GameAction = Lumina.Excel.Sheets.Action;

namespace Phantasmagoria.Interop.Effects;

// Which abilities, statuses and waymarks play each effect file, read from the sheets that point at one.
internal sealed class EffectUsers
{
    private const string Casting = "Cast";
    private const string Lasting = "Status";
    private const string Waymark = "Waymark";

    private readonly Dictionary<string, Users> ofGroundMarkers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Users> ofCommonEffects = new(StringComparer.Ordinal);

    public EffectUsers(IDataManager data)
    {
        // Statuses are read before abilities so that their names come ahead of those of abilities only enemies use.
        foreach (var status in data.GetExcelSheet<Status>())
        {
            var name = status.Name.ExtractText();
            if (status.VFX.ValueNullable is { } loop)
            {
                foreach (var looping in loop.VFX)
                {
                    Add(looping.ValueNullable, name, false, Lasting);
                }
            }

            Add(status.HitEffect.ValueNullable?.Location.ValueNullable, name, false, Lasting);
        }

        foreach (var action in data.GetExcelSheet<GameAction>())
        {
            var name = action.Name.ExtractText();
            foreach (var marker in new[] { action.Omen, action.OmenAlt })
            {
                if (marker.ValueNullable?.Path.ExtractText() is { Length: > 0 } file)
                {
                    var users = UsersOf(ofGroundMarkers, file);
                    users.Add(name, action.IsPlayerAction, null);
                    users.CastTypes.Add(action.CastType);
                }
            }

            Add(action.VFX.ValueNullable?.VFX.ValueNullable, name, action.IsPlayerAction, Casting);
            Add(action.AnimationStart.ValueNullable?.VFX.ValueNullable, name, action.IsPlayerAction, Casting);
        }

        foreach (var marker in data.GetExcelSheet<FieldMarker>())
        {
            Add(marker.VFX.ValueNullable, marker.Name.ExtractText(), true, Waymark);
        }
    }

    public EffectLabel GroundMarker(string file)
    {
        var users = ofGroundMarkers.GetValueOrDefault(file);
        var shape = GroundMarkerShape.Agreed(
            GroundMarkerShape.FromFileName(file),
            users is null ? null : GroundMarkerShape.FromCastTypes(users.CastTypes));
        return new EffectLabel(file, shape?.Label, users?.InOrder());
    }

    public EffectLabel CommonEffect(string file) =>
        ofCommonEffects.GetValueOrDefault(file) is { } users
            ? new EffectLabel(file, users.Kinds.Count == 1 ? users.Kinds.First() : null, users.InOrder())
            : new EffectLabel(file);

    private static Users UsersOf(Dictionary<string, Users> all, string file)
    {
        if (!all.TryGetValue(file, out var users))
        {
            all[file] = users = new Users();
        }

        return users;
    }

    private void Add(VFX? effect, string user, bool isPlayerFacing, string kind)
    {
        if (effect?.Location.ExtractText() is { Length: > 0 } file && !string.IsNullOrWhiteSpace(user))
        {
            UsersOf(ofCommonEffects, file).Add(user, isPlayerFacing, kind);
        }
    }

    private sealed class Users
    {
        private readonly List<string> playerFacing = [];
        private readonly List<string> others = [];

        public List<byte> CastTypes { get; } = [];

        public HashSet<string> Kinds { get; } = [];

        public void Add(string name, bool isPlayerFacing, string? kind)
        {
            (isPlayerFacing ? playerFacing : others).Add(name);
            if (kind is not null)
            {
                Kinds.Add(kind);
            }
        }

        public IReadOnlyList<string> InOrder() => EffectLabel.NamesInOrder(playerFacing, others);
    }
}
