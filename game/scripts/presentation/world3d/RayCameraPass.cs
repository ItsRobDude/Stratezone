using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>Each camera supplies its own buffers. The terrain owns the shared ray scene and pipeline.</summary>
internal sealed partial class RayCameraPass : CompositorEffect
{
    internal enum View { Terrain, Models, Lake }

    private readonly TerrainRayEffect? _effect;
    private readonly View _view;

    public RayCameraPass() { }

    internal RayCameraPass(TerrainRayEffect effect, View view)
    {
        _effect = effect;
        _view = view;
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = AccessResolvedDepth = NeedsNormalRoughness = true;
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData) => _effect?.Render(_view, renderData);
}
