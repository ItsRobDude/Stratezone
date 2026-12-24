using Godot;
using Stratezone.Presentation.Sound;
using Stratezone.Simulation;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;
using Units = Stratezone.Simulation.ContentIds.Units;

namespace Stratezone.Presentation.World3D;

/// <summary>How buildings and vehicles look while they are damaged, how they go and what they leave behind.</summary>
public partial class MissionUnitLayer
{
    private static readonly StringName Hurt = "hurt";
    // They stay for the rest of the mission. Past the limit the oldest fades.
    private const int MostWreckage = 20;
    private const float FallSeconds = 0.34f;
    // It changes nothing on screen, but walls and roofs no longer cut through an explosion.
    private static readonly Vector3 TowardCamera = new(0, Mathf.Sin(Tilt), Mathf.Cos(Tilt));
    private readonly List<(float Wait, Vector3 At, float Radius)> _blasts = [];
    // Explosions that follow the first one, each at its own pitch. No two buildings go down with the same sound.
    private readonly List<(float Wait, Vector3 At, float Pitch, float Strength)> _afterBangs = [];
    private readonly List<Wreckage> _wreckage = [];
    private readonly Rubble _rubble = new();
    private ShaderMaterial _scorch = null!;
    internal Puffs Puffs { get; private set; } = null!;

    private void ReadyDamage()
    {
        _scorch = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/scorch.gdshader") };
        _viewport.AddChild(Puffs = new Puffs());
    }

    // Places on the roof where it burns, in meters from the middle. The first one smokes first.
    private static (Vector2[] Spots, float Size) BuildingFires(string id) => id switch
    {
        Buildings.ColonyHub => ([new(-3.3f, 1.9f), new(1.2f, 0.9f), new(3.3f, -0.6f)], 1.5f),
        Buildings.Barracks => ([new(-0.9f, 1.3f), new(1.9f, 0.5f), new(0.2f, -1.3f)], 1.15f),
        Buildings.PowerPlant => ([new(-0.9f, 0.7f), new(0.8f, -0.3f)], 1),
        Buildings.ExtractorRefinery => ([new(-1.5f, 1), new(1.4f, -0.8f)], 0.95f),
        Buildings.Pylon => ([new(0.1f, 0.25f)], 0.62f),
        _ => ([new(-0.4f, 0.5f), new(0.5f, -0.1f)], 0.78f)
    };

    internal static Blaze VehicleFires(string id) => id == Units.Rover
        ? new Blaze([new(0.1f, 1.35f, 1.5f), new(-0.3f, 1.3f, -1.4f)], 0.62f)
        : new Blaze([new(-0.4f, 1.5f, -1.6f), new(0.5f, 1.5f, -1.4f)], id == Units.Tank ? 0.85f : 0.75f);

    private static Blaze FiresOn(string id, MeshInstance3D[] meshes)
    {
        // The model is new and still stands in the middle of the world.
        var (spots, size) = BuildingFires(id);
        return new Blaze([.. spots.Select(spot =>
            SurfaceImpact(meshes, new Vector3(spot.X, 30, spot.Y), new Vector3(spot.X, 0, spot.Y)))], size);
    }

    private void AdvanceDamage(float delta)
    {
        foreach (var (id, building) in _structures)
        {
            if (building.Falling) continue;
            if (!building.Root.Visible)
            {
                building.Seen = false;
                continue;
            }
            var changed = building.Blaze.Advance(Puffs, building.Root.Transform, building.Stage, delta, !building.Seen);
            building.Seen = true;
            if (!changed) continue;
            foreach (var mesh in building.Meshes)
            {
                mesh.MaterialOverlay = building.Blaze.Soot > 0 ? _scorch : null;
                mesh.SetInstanceShaderParameter(Hurt, new Vector2(building.Blaze.Soot, id * 0.37f % 1));
            }
        }
        for (var i = _blasts.Count - 1; i >= 0; i--)
        {
            var (wait, at, radius) = _blasts[i];
            _blasts[i] = (wait - delta, at, radius);
            if (wait > 0) continue;
            _blasts.RemoveAt(i);
            _bursts.Burst(at, radius, ground: false);
        }
        for (var i = _afterBangs.Count - 1; i >= 0; i--)
        {
            var bang = _afterBangs[i];
            _afterBangs[i] = bang with { Wait = bang.Wait - delta };
            if (bang.Wait > 0) continue;
            _afterBangs.RemoveAt(i);
            Hear(Sfx.ShellExplosion, bang.At, bang.Pitch, bang.Strength);
        }
        // He would be hidden inside it.
        if (_wreckage.Exists(wreck => wreck.Footprint == null))
            foreach (var model in _models.Values)
                if (model.VisiblePosition is { } at) FadeWrecksAt(at, model.Girth);
        _wreckage.RemoveAll(wreck => !wreck.Advance(Puffs, delta));
        Puffs.Advance(delta);
    }

    private void FadeWrecksAt(Vector3 at, float girth)
    {
        foreach (var wreck in _wreckage)
            if (wreck.Holds(at, girth)) wreck.Fade();
    }

    private void Keep(Wreckage wreck)
    {
        _wreckage.Add(wreck);
        foreach (var old in _wreckage.Where(old => !old.Fading).SkipLast(MostWreckage).ToArray()) old.Fade();
    }

    /// <summary>A row of explosions through the building, with the dust of it falling down.</summary>
    private void BlowUp(BuildingState building, float height)
    {
        var middle = Ground(new Vector2(building.Position.X, building.Position.Y));
        var reach = building.Footprint.BoundingRadius / PixelsPerMeter;
        var count = Mathf.Clamp(Mathf.RoundToInt(reach * 1.5f), 2, 8);
        if (reach < 2) Hear(Sfx.TowerFalls, middle);
        // The bigger it is, the deeper and longer.
        else Hear(Sfx.BuildingFalls, middle, Mathf.Lerp(1.15f, 0.82f, Mathf.Clamp((reach - 2) / 4, 0, 1)));
        for (var i = 0; i < count; i++)
        {
            var turn = (i + GD.Randf() * 0.6f) * Mathf.Tau / count;
            var away = i == 0 ? 0 : reach * 0.5f;
            var wait = i * 0.07f;
            // The later ones are lower, because the roof comes down.
            var up = height * (i == 0 ? 0.45f : (0.2f + 0.4f * GD.Randf()) * Mathf.Max(0.2f, 1 - wait / FallSeconds));
            var at = middle + new Vector3(Mathf.Cos(turn) * away, up, Mathf.Sin(turn) * away) + TowardCamera * reach;
            _blasts.Add((wait, at, i == 0 ? Mathf.Clamp(reach * 0.8f, 1.4f, 3.8f) : Mathf.Clamp(reach * 0.5f, 1, 2.3f)));
        }
        for (var i = Mathf.Min(3, Mathf.FloorToInt(reach / 1.6f)); i > 0; i--)
            _afterBangs.Add((i * Mathf.Lerp(0.16f, 0.34f, GD.Randf()), middle, Mathf.Lerp(0.6f, 1.1f, GD.Randf()), Mathf.Lerp(0.35f, 0.7f, GD.Randf())));
        Billow(middle, reach * 0.8f, Mathf.RoundToInt(5 + reach * 4), Mathf.Clamp(reach * 0.36f, 0.7f, 1.6f));
    }

    private void Billow(Vector3 middle, float reach, int count, float size)
    {
        for (var i = 0; i < count; i++)
        {
            var turn = (i + GD.Randf()) * Mathf.Tau / count;
            var outward = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            Puffs.Add(PuffKind.Cloud, middle + outward * reach * Mathf.Sqrt(GD.Randf()) + Vector3.Up * 0.5f,
                outward * Mathf.Lerp(0.8f, 3.2f, GD.Randf()) + Vector3.Up * Mathf.Lerp(0.3f, 1.8f, GD.Randf()),
                size * Mathf.Lerp(0.7f, 1.3f, GD.Randf()), Mathf.Lerp(1.6f, 3.6f, GD.Randf()));
        }
    }

    private void LeaveRubble(BuildingState building)
    {
        var at = Ground(new Vector2(building.Position.X, building.Position.Y));
        var heap = _rubble.Heap(building);
        if (heap != null)
        {
            heap.Position = at;
            _viewport.AddChild(heap);
        }
        var bounds = FootprintDrawing.GetBounds(building.Definition.Footprint);
        var (spots, size) = BuildingFires(building.Definition.Id);
        Keep(new Wreckage(_viewport, heap, at + Flat(bounds.GetCenter()), 0, bounds.Size / 2 / PixelsPerMeter * 1.45f,
            new Blaze([.. spots.Select(spot => new Vector3(spot.X, 0.25f, spot.Y) * 0.8f)], size * 0.8f))
        {
            Footprint = building.Footprint
        });
    }

    /// <summary>Whoever builds on it clears it away.</summary>
    private void ClearRubbleUnder(BuildingState building) => _wreckage.RemoveAll(wreck =>
    {
        var covered = wreck.Footprint?.DistanceTo(building.Footprint) <= 0 || wreck.Footprint == null && building.Footprint.IsWithin(
            new SimVector2(wreck.Position.X * PixelsPerMeter, wreck.Position.Z * PixelsPerMeter), wreck.Girth * PixelsPerMeter);
        if (covered) wreck.Release();
        return covered;
    });

    /// <summary>It blows up and stays as a burnt wreck, also when the player only finds it later.</summary>
    private void WreckVehicle(UnitState unit, MissionUnitModel? model)
    {
        var at = Ground(new Vector2(unit.Position.X, unit.Position.Y));
        _blasts.Add((0, at + Vector3.Up * 0.8f + TowardCamera * 2, 2.1f));
        _blasts.Add((0.16f, at + new Vector3(GD.Randf() - 0.5f, 1.3f, GD.Randf() - 0.5f) + TowardCamera * 2, 1.5f));
        Billow(at, 0.9f, 7, 0.8f);
        Hear(Sfx.VehicleExplosion, at, unit.Definition.Id switch { Units.Rover => 1.18f, Units.Tank => 0.84f, _ => 0.98f });
        if (model == null)
        {
            if (SceneFor(unit.Definition.Id)?.Instantiate<Node3D>() is not { } root) return;
            _viewport.AddChild(root);
            model = new MissionUnitModel(root, unit);
        }
        if (model.Wreck(at) is not { } wreck) return;
        wreck.Name = $"Wreck_{unit.EntityId}";
        // Two wrecks in one place would stick through each other.
        FadeWrecksAt(at, model.Girth);
        Keep(new Wreckage(_viewport, wreck, at, wreck.Rotation.Y, new Vector2(2.1f, 3.3f), VehicleFires(unit.Definition.Id)) { Girth = model.Girth });
    }

    private void ClearDamage()
    {
        _blasts.Clear();
        _afterBangs.Clear();
        foreach (var wreck in _wreckage) wreck.Release();
        _wreckage.Clear();
        Puffs.Clear();
    }
}
