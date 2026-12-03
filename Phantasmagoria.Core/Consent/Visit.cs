using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Consent;

public enum Attendance
{
    Asked,
    Joined,
    Left,
    Declined,
    Paused,
}

// One stay at a venue. A troupe the player always joins is in view from anywhere in its ward;
// any other is a matter only while the player stands on the plot or inside, and is asked afresh on each return.
// A paused group shows nothing and asks nothing, wherever its venue is and however it was reached.
public sealed record Visit(
    Guid VenueId,
    Guid TroupeId,
    string VenueName,
    string TroupeName,
    Attendance Attendance,
    bool IsOnThePremises = true,
    VenueAccess Access = VenueAccess.Member,
    bool IsSite = false,
    bool HoldsAdult = false)
{
    public bool IsJoined => Attendance == Attendance.Joined;

    // What the standing choice about this visit is kept under: the venue when it was reached as the public, otherwise its troupe.
    public Guid ChoiceKey => Access == VenueAccess.Public ? VenueId : TroupeId;

    public static Visit? Continuing(Visit? visit, SharedStage? stage, bool isOnThePremises, ConsentBook book)
    {
        if (stage is null)
        {
            return null;
        }

        var underway = visit is not null && visit.VenueId == stage.VenueId && visit.Access == stage.Access ? visit with { IsOnThePremises = isOnThePremises } : null;
        if (book.IsPaused(stage.TroupeId))
        {
            return !isOnThePremises ? null : underway is { Attendance: Attendance.Paused } ? underway : Arriving(stage, Attendance.Paused, true);
        }

        // Resumed: the visit starts afresh, as if the player had just arrived.
        if (underway is { Attendance: Attendance.Paused })
        {
            underway = null;
        }

        var joining = book.JoiningOf(stage);
        if (joining == Joining.Always)
        {
            return underway ?? Arriving(stage, Attendance.Joined, isOnThePremises);
        }

        if (!isOnThePremises)
        {
            return null;
        }

        return joining == Joining.Never
            ? underway is { Attendance: Attendance.Declined } ? underway : Arriving(stage, Attendance.Declined, true)
            : underway ?? Arriving(stage, Attendance.Asked, true);
    }

    private static Visit Arriving(SharedStage stage, Attendance attendance, bool isOnThePremises) =>
        new(stage.VenueId, stage.TroupeId, stage.VenueName, stage.TroupeName, attendance, isOnThePremises, stage.Access, stage.IsSite, stage.HoldsAdult);
}
