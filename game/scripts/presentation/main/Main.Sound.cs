using Godot;
using Stratezone.Presentation.Sound;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;
using Units = Stratezone.Simulation.ContentIds.Units;

/// <summary>What can be heard. The 3D layer reports blasts and the shots on camera, everything else is noticed here.</summary>
public partial class Main
{
    private const float LookAroundSeconds = 0.25f;
    private GameSounds? _sounds;
    private readonly Dictionary<int, string> _heardBuildings = [];
    private readonly Dictionary<int, float> _towerCooldowns = [];
    private readonly Dictionary<int, float> _heardUnseen = [];
    private readonly Dictionary<int, SimVector2> _vehiclePlaces = [];
    private readonly HashSet<int> _drivingVehicles = [];
    private MapRegionDefinition[] _woods = [];
    private MapRegionDefinition[] _waters = [];
    private float _untilLookAround;
    private float _forestShare;
    private float _lakeShare;

    private void SetupSounds()
    {
        _worldRoot!.AddChild(_sounds = new GameSounds
        {
            Name = "Sounds",
            IsKnown = IsKnownToPlayer
        });
    }

    private void ResetSounds()
    {
        _sounds?.Clear();
        _heardBuildings.Clear();
        _towerCooldowns.Clear();
        _heardUnseen.Clear();
        _vehiclePlaces.Clear();
        _drivingVehicles.Clear();
        _untilLookAround = 0;
        var regions = _simulation?.Map?.TerrainRegions ?? [];
        _woods = regions.Where(region => region.Tags.Contains("forest")).ToArray();
        _waters = regions.Where(region => region.RegionType == "water").ToArray();
        // What stands at the start was not just built.
        foreach (var building in _simulation?.Buildings ?? []) _heardBuildings[building.EntityId] = building.Definition.Id;
    }

    /// <summary>After every simulation step, so nothing is heard twice or missed.</summary>
    private void HearStep()
    {
        if (_simulation is null || _sounds is null) return;
        foreach (var unit in _simulation.Units)
        {
            // On camera his shot is heard when the barrel flashes, after he has raised it.
            if (unit.JustAttacked && _unitLayer?.ShowsShotsOf(unit.EntityId) != true)
            {
                _heardUnseen[unit.EntityId] = _simulation.ElapsedSeconds;
                HearShot(_sounds, unit);
            }
            if (!IsVehicle(unit)) continue;
            var moved = _vehiclePlaces.TryGetValue(unit.EntityId, out var before) && before.DistanceTo(unit.Position) > 0.05f;
            _vehiclePlaces[unit.EntityId] = unit.Position;
            if (moved && !unit.IsDestroyed) _drivingVehicles.Add(unit.EntityId);
            else _drivingVehicles.Remove(unit.EntityId);
        }
        foreach (var building in _simulation.Buildings)
        {
            if (building.IsDestroyed) continue;
            var id = building.Definition.Id;
            if (!_heardBuildings.TryGetValue(building.EntityId, out var known) || known != id)
            {
                // A tower upgrade is a new part on the same building.
                _sounds.Play(Sfx.BuildingPlaced, OnMap(building.Position), known != null ? 1.2f : id is Buildings.Pylon ? 1.1f : 1);
                _heardBuildings[building.EntityId] = id;
            }
            if (id is Buildings.GunTower or Buildings.RocketTower) HearTower(_sounds, building);
        }
    }

    private static bool IsVehicle(UnitState unit) => unit.Definition.Id is Units.Rover or Units.MediumTank or Units.Tank;

    private static Vector2 OnMap(SimVector2 at) => new(at.X, at.Y);

    /// <summary>The barrel flashed on camera. If he came into view with his gun already up, that shot was heard before.</summary>
    private void HearFlash(UnitState unit)
    {
        if (_simulation is null || _sounds is null || _heardUnseen.TryGetValue(unit.EntityId, out var heard) && _simulation.ElapsedSeconds - heard < unit.Definition.AttackCooldown / 2) return;
        HearShot(_sounds, unit);
    }

    private static void HearShot(GameSounds sounds, UnitState unit)
    {
        var at = OnMap(unit.Position);
        switch (unit.Definition.Id)
        {
            case Units.Rifleman: sounds.Play(Sfx.Rifle, at); break;
            // A shorter barrel.
            case Units.Cadet: sounds.Play(Sfx.Rifle, at, 1.14f, 0.8f); break;
            case Units.Commander: sounds.Play(Sfx.Pistol, at); break;
            case Units.Guardian: sounds.Play(Sfx.EnergyCannon, at); break;
            case Units.MediumTank:
                sounds.Play(Sfx.TankGun, at, 1.12f, 0.9f);
                sounds.Play(Sfx.TankBoom, at, 0.72f, 0.8f);
                break;
            case Units.Tank:
                sounds.Play(Sfx.TankGun, at, 0.88f);
                sounds.Play(Sfx.TankBoom, at, 0.55f);
                break;
        }
    }

    // A tower has no flash of its own to go by. Its cooldown only ever jumps up when it fires.
    private void HearTower(GameSounds sounds, BuildingState tower)
    {
        var fired = tower.AttackCooldownRemaining > _towerCooldowns.GetValueOrDefault(tower.EntityId) + 0.01f;
        _towerCooldowns[tower.EntityId] = tower.AttackCooldownRemaining;
        if (!fired) return;
        if (tower.Definition.Id == Buildings.GunTower)
        {
            sounds.Play(Sfx.GunTower, OnMap(tower.Position));
            return;
        }
        sounds.Play(Sfx.RocketLaunch, OnMap(tower.Position));
        if (tower.LastAttackTargetPosition is { } hit) sounds.Play(Sfx.ShellExplosion, OnMap(hit), 1.15f, 0.7f);
    }

    /// <summary>Once a frame, for what goes on and on.</summary>
    private void HearFrame(float delta)
    {
        if (_simulation is null || _sounds is null) return;
        var view = GetExpandedCameraWorldBounds(0);
        _sounds.Muted = _mapEditorEnabled;
        _sounds.Listen(view, CurrentCameraZoom(), delta);
        var loops = _sounds.Loops;
        var fighting = _simulation.MissionState.Status == MissionStatus.Active;
        foreach (var unit in _simulation.Units)
        {
            if (unit.IsDestroyed) continue;
            if (IsVehicle(unit))
            {
                if (fighting && _drivingVehicles.Contains(unit.EntityId)) HoldEngine(unit);
                if (Blaze.Stage(unit.Health, unit.Definition.Health) == Blaze.Burning) Hold(Hum.Fire, unit.EntityId, unit.Position);
            }
            else if (fighting && unit.ActiveRepair is { } work) Hold(Hum.Welding, unit.EntityId, work.Point);
        }
        foreach (var building in _simulation.Buildings)
            if (!building.IsDestroyed && Blaze.Stage(building.Health, building.Definition.Health) == Blaze.Burning)
                Hold(Hum.Fire, building.EntityId, building.Position);
        var middle = GroundLift.ToMap(view.GetCenter());
        foreach (var wall in _simulation.EnergyWalls)
        {
            var nearest = Geometry2D.GetClosestPointToSegment(middle, OnMap(wall.Start), OnMap(wall.End));
            Hold(Hum.EnergyWall, wall.StartAnchorEntityId * 1000 + wall.EndAnchorEntityId, ToSim(nearest));
        }
        LookAround(view, delta);
        loops.Background(Hum.Meadow, 1 - Mathf.Max(_forestShare, _lakeShare) * 0.6f);
        loops.Background(Hum.Forest, _forestShare);
        loops.Background(Hum.Lake, _lakeShare);
        loops.Advance(delta);

        void Hold(Hum hum, int source, SimVector2 at, float pitch = 1) =>
            loops.Hold(hum, source, OnMap(at), _simulation!.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, at), pitch);

        // Every vehicle has its own pitch and wavers a little, or a column of them sounds like one engine.
        void HoldEngine(UnitState unit)
        {
            var id = unit.EntityId;
            var own = 0.92f + id * 0.618f % 1 * 0.16f + 0.015f * Mathf.Sin(_simulation!.ElapsedSeconds * (1.1f + id % 5 * 0.23f) + id);
            if (unit.Definition.Id == Units.Rover)
            {
                Hold(Hum.RoverEngine, id, unit.Position, own * 1.1f);
                return;
            }
            var size = unit.Definition.Id == Units.Tank ? 0.8f : 1.14f;
            Hold(Hum.TankEngine, id, unit.Position, own * size);
            Hold(Hum.TankTracks, id, unit.Position, own * (0.4f + 0.6f * size));
        }
    }

    /// <summary>How much of what the player sees is forest, and how much is water. A third of the screen is enough to hear it fully.</summary>
    private void LookAround(Rect2 view, float delta)
    {
        _untilLookAround -= delta;
        if (_untilLookAround > 0) return;
        _untilLookAround = LookAroundSeconds;
        const int Across = 8, Down = 5;
        int woods = 0, water = 0;
        for (var i = 0; i < Across * Down; i++)
        {
            var at = ToSim(view.Position + view.Size * new Vector2((i % Across + 0.5f) / Across, (i / Across + 0.5f) / Down));
            if (!_simulation!.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, at)) continue;
            if (_waters.Any(region => region.Contains(at))) water++;
            else if (_woods.Any(region => region.Contains(at))) woods++;
        }
        _forestShare = Mathf.Min(1, woods * 3f / (Across * Down));
        _lakeShare = Mathf.Min(1, water * 3f / (Across * Down));
    }
}
