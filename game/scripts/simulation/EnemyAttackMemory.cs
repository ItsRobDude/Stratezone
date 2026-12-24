using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// One observation per finished group. A moving attacker leaves no live target or position to follow.
internal sealed record AttackLoss(float Seconds, SimVector2 Position, int? TowerId, bool Armor);

internal sealed class EnemyAttackMemory
{
    private readonly List<AttackLoss> _recent = [];
    public bool HasObservations => _recent.Count > 0 || Pending is not null;
    public AttackLoss? Pending { get; set; }
    public AttackLoss? Response { get; private set; }

    public void FinishGroup(EnemyAdaptationSettings settings, float now)
    {
        var loss = Pending;
        Pending = null;
        if (loss is null || !settings.Enabled || now - loss.Seconds >= settings.MemorySeconds) return;
        _recent.Add(loss);
        Reconsider(settings);
    }

    public void Expire(EnemyAdaptationSettings settings, float now, Func<int, bool> towerActive)
    {
        if (Pending?.TowerId is { } pending && !towerActive(pending)) Pending = Pending with { TowerId = null };
        var changed = false;
        for (var index = _recent.Count - 1; index >= 0; index--)
        {
            var loss = _recent[index];
            if (now - loss.Seconds < settings.MemorySeconds && (loss.TowerId is not { } id || towerActive(id))) continue;
            _recent.RemoveAt(index);
            changed = true;
        }
        if (changed) Reconsider(settings);
    }

    private void Reconsider(EnemyAdaptationSettings settings)
    {
        Response = null;
        if (_recent.Count < settings.AfterLostGroups) return;
        var radius = RtsSimulation.ToWorldRadius(settings.LossRadius);
        for (var index = _recent.Count - 1; index >= 0; index--)
        {
            var loss = _recent[index];
            var nearby = 0;
            var armor = 0;
            var tower = 0;
            foreach (var other in _recent)
            {
                if (loss.TowerId.HasValue && loss.TowerId == other.TowerId) tower++;
                if (other.Position.DistanceTo(loss.Position) > radius) continue;
                nearby++;
                if (other.Armor) armor++;
            }
            if (tower >= settings.AfterLostGroups) Response = loss;
            else if (nearby >= settings.AfterLostGroups)
                Response = loss with { TowerId = null, Armor = armor >= settings.AfterLostGroups };
            if (Response is not null) return;
        }
    }
}
