namespace Phantasmagoria.Interop.Staging;

internal interface ISceneStage
{
    int LiveCount { get; }

    void Tend(TimeSpan elapsed);

    void SetVisible(bool shouldBeVisible);

    void DestroyAll(string cause);
}
