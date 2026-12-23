using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

namespace Stratezone.Presentation.World3D;

/// <summary>First Landing's flat meadow. Its worn track follows the mission's markers.</summary>
public partial class MissionMeadow : MissionTerrain
{
    protected override void BuildLand(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers)
    {
        Surface.Shader = GD.Load<Shader>("res://scripts/presentation/world3d/meadow.gdshader");
        View.AddChild(new MeshInstance3D
        {
            Name = "Meadow", Mesh = new PlaneMesh { Size = new(330, 330) },
            Position = new(0, -0.008f, 0), MaterialOverride = Surface,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        Vector2 Mark(string id) => Meters(markers[id].Position);
        Surface.SetShaderParameter("base", Mark("player_base"));
        Surface.SetShaderParameter("foe", Mark("enemy_base"));
        Surface.SetShaderParameter("crossing", (Mark("enemy_defense") + Mark("enemy_defense_south")) / 2);
        Surface.SetShaderParameter("rally", Mark("enemy_rally"));
    }
}
