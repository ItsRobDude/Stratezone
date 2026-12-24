using Godot;
using Stratezone.Simulation;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// The map's bridges, whole or collapsed. The models fit the crossings of Wells at the Ridge and stretch to any other
/// size. The road runs along the longer side.
/// </summary>
internal sealed class BridgeModels
{
    // The same size as in tools/art/build_bridge.py.
    private static readonly Vector2 ModelSize = new Vector2(262, 176) / ScaleFactor;
    private readonly List<(BridgeState State, Node3D Whole, Node3D Broken)> _bridges = [];
    private readonly HashSet<BridgeState> _falling = [];

    /// <summary>Where traffic wears the ground at both ends: the middle and half the size of each spot.</summary>
    public List<Vector4> Approaches { get; } = [];

    /// <summary>The bridges that fell since the last update. They look whole until somebody calls Collapse.</summary>
    public List<BridgeState> Fallen { get; } = [];

    /// <summary>False when the models are missing.</summary>
    public bool Build(Node parent, RtsSimulation sim)
    {
        if (sim.Bridges.Count == 0) return true;
        var paint = GD.Load<Material>("res://assets/models/studies/field_buildings/field_paint.tres");
        PackedScene? Load(string id)
        {
            var glb = $"res://assets/models/props/bridge/{id}.glb";
            return MissionUnitLayer.LoadModel(glb, glb);
        }
        if (Load("bridge_whole") is not { } whole || Load("bridge_broken") is not { } broken) return false;
        foreach (var state in sim.Bridges)
        {
            var size = Meters(state.Definition.Shape == "circle" ? new SimVector2(2, 2) * state.Definition.Radius : state.Definition.Size);
            var turned = size.Y > size.X;
            if (turned) size = new Vector2(size.Y, size.X);
            var at = Meters(state.Center);
            Node3D Place(PackedScene scene, string name)
            {
                var model = scene.Instantiate<Node3D>();
                model.Name = $"{name}_{state.Id}";
                model.Transform = new Transform3D(
                    new Basis(Vector3.Up, turned ? Mathf.Pi / 2 : 0) * Basis.FromScale(new Vector3(size.X / ModelSize.X, 1, size.Y / ModelSize.Y)),
                    new Vector3(at.X, sim.Ground?.HeightAt(state.Center) ?? 0, at.Y));
                foreach (var mesh in model.FindChildren("*", "MeshInstance3D", true, false).Append(model).OfType<MeshInstance3D>())
                    mesh.MaterialOverride = paint;
                parent.AddChild(model);
                return model;
            }
            var along = turned ? Vector2.Down : Vector2.Right;
            var half = along * 0.3f + along.Orthogonal().Abs() * size.Y * 0.32f;
            foreach (var end in new[] { at - along * (size.X / 2 - 0.5f), at + along * (size.X / 2 - 0.5f) })
                Approaches.Add(new Vector4(end.X, end.Y, half.X, half.Y));
            var bridge = (state, Place(whole, "Whole"), Place(broken, "Broken"));
            _bridges.Add(bridge);
            Show(bridge);
        }
        return true;
    }

    /// <summary>True when a bridge was repaired and looks different now.</summary>
    public bool Update()
    {
        var changed = false;
        Fallen.Clear();
        foreach (var bridge in _bridges)
        {
            if (bridge.Whole.Visible == bridge.State.IsIntact) continue;
            if (bridge.State.IsIntact)
            {
                Show(bridge);
                changed = true;
            }
            else if (_falling.Add(bridge.State)) Fallen.Add(bridge.State);
        }
        return changed;
    }

    /// <summary>The shell has arrived.</summary>
    public void Collapse(BridgeState state) => Show(_bridges.Find(bridge => bridge.State == state));

    private void Show((BridgeState State, Node3D Whole, Node3D Broken) bridge)
    {
        _falling.Remove(bridge.State);
        bridge.Whole.Visible = bridge.State.IsIntact;
        bridge.Broken.Visible = !bridge.State.IsIntact;
    }
}
