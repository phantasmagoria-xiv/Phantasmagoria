namespace Phantasmagoria.Interop.Staging;

internal interface ISceneStage
{
    int LiveCount { get; }

    // How the Diagnostics page names its share of each frame.
    string Name => GetType().Name.Replace("Stage", string.Empty) + " upkeep";

    void Tend(TimeSpan elapsed);

    void SetVisible(bool shouldBeVisible);

    void DestroyAll(string cause);
}
