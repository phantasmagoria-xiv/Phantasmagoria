namespace Phantasmagoria.Core.Stages;

public static class StageClassifier
{
    public static StageLocation Classify(HousingReading reading)
    {
        if (!reading.IsLoggedIn)
        {
            return StageLocation.Nowhere;
        }

        var kind = reading switch
        {
            { IsInsideHouse: true } => StageKind.Interior,
            { IsInWard: true, Plot: >= 0 } => StageKind.Yard,
            { IsInWard: true } => StageKind.Ward,
            _ => StageKind.OpenWorld,
        };

        var isHousing = kind != StageKind.OpenWorld;
        return new StageLocation(
            kind,
            reading.WorldId,
            reading.TerritoryType,
            isHousing ? reading.Ward : -1,
            kind is StageKind.Yard or StageKind.Interior ? reading.Plot : -1,
            kind == StageKind.Interior ? reading.Room : -1,
            isHousing ? reading.Division : 0);
    }
}
