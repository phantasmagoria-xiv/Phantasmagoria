using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Consent;

public enum Attendance
{
    Asked,
    Joined,
    Left,
    Declined,
}

// One stay at a venue. Moving between its rooms and yard is the same visit; walking away ends it.
public sealed record Visit(Guid VenueId, Guid TroupeId, string VenueName, string TroupeName, Attendance Attendance)
{
    public bool IsJoined => Attendance == Attendance.Joined;

    public static Visit? Continuing(Visit? visit, SharedStage? stage, ConsentBook book)
    {
        if (stage is null)
        {
            return null;
        }

        if (visit is not null && visit.VenueId == stage.VenueId)
        {
            return visit;
        }

        var attendance = book.JoiningOf(stage.TroupeId, stage.IsOwnedByThePlayer) switch
        {
            Joining.Always => Attendance.Joined,
            Joining.Never => Attendance.Declined,
            _ => Attendance.Asked,
        };
        return new Visit(stage.VenueId, stage.TroupeId, stage.VenueName, stage.TroupeName, attendance);
    }
}
