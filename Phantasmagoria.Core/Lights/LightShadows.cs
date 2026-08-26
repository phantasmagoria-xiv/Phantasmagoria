namespace Phantasmagoria.Core.Lights;

// What casts shadows in a light. Shadows cost every guest's graphics card, so a scene may have only a few lights that cast them.
public enum LightShadows
{
    None,
    People,
    Everything,
}
