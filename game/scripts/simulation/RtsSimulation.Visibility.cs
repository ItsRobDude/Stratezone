namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    public bool IsVisibleToFaction(string factionId, SimVector2 position)
    {
        return GetFogForFaction(factionId).IsExplored(position);
    }

    public bool IsCurrentlyObservedByFaction(string factionId, SimVector2 position)
    {
        return GetFogForFaction(factionId).IsVisible(position);
    }

    public bool IsExploredByFaction(string factionId, SimVector2 position)
    {
        return GetFogForFaction(factionId).IsExplored(position);
    }

    private void RecomputeFog()
    {
        FogOfWarSystem.Recompute(_playerFog, _enemyFog, _buildings, _units);
    }

    private FogOfWarState GetFogForFaction(string factionId)
    {
        return factionId == ContentIds.Factions.PrivateMilitary ? _enemyFog : _playerFog;
    }

    private void RevealDestroyedBuildingUnits()
    {
        foreach (var building in _buildings)
        {
            if (!building.IsDestroyed || building.Definition.DestroyedReveal is not { } reveal) continue;
            var released = _releasedUnitCounts.GetValueOrDefault(building.EntityId);
            if (released >= reveal.Count) continue;

            // The demolished foundation is the one site guaranteed to have been
            // clear when built. Search from there, never from a fixed side offset.
            var grid = GetNavigationGrid();
            var definition = _catalog.GetUnit(reveal.UnitId);
            while (released < reveal.Count && TryFindSpawnPoint(grid, building.Position, building.Position, definition,
                building.FactionId, out var point, out _))
            {
                _releasedUnitCounts[building.EntityId] = ++released;
                TurnOnWhoeverCameOut(building, AddUnit(reveal.UnitId, building.FactionId, point, reveal.Occupant));
            }
        }
    }

    private void UpdateMissionState()
    {
        if (MissionState.Status != MissionStatus.Active) return;

        // An occupied wreck can delay a release. A win must wait for those
        // enemies, even if another AddUnit triggers evaluation during this tick.
        var result = _missionObjectives.Evaluate(_units, _buildings);
        if (result.Status == MissionStatus.Won && _buildings.Any(b =>
            b.IsDestroyed && b.FactionId == ContentIds.Factions.PrivateMilitary &&
            b.Definition.DestroyedReveal is { } reveal && _releasedUnitCounts.GetValueOrDefault(b.EntityId) < reveal.Count)) return;
        MissionState = result;
    }
}
