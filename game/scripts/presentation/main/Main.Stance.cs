using Godot;
using Stratezone.Simulation;

public partial class Main
{
    private UnitState[] SelectedKneelers() => SelectedUnits().Where(unit => unit.Definition.CanKneel).ToArray();

    private static bool AllKneel(UnitState[] kneelers) => kneelers.Length > 0 && kneelers.All(unit => unit.IsToldToKneel);

    private bool HandleStanceHotkey(Key keycode)
    {
        if (keycode != Key.K) return false;
        ToggleKneel();
        return true;
    }

    // One press gets everybody down, also when some of them already are. The next one gets them up.
    private void ToggleKneel()
    {
        var kneelers = SelectedKneelers();
        var kneel = !AllKneel(kneelers);
        QueueUnitOrders(kneelers.Select(unit => (SimulationCommand)new KneelUnitCommand(unit.EntityId, kneel)).ToArray(),
            kneel ? "ui.action.units_kneeling" : "ui.action.units_standing_up", SimulationMessage.Args(),
            "ui.action.selected_units_cannot_kneel");
    }

    private CommandPanelAction? KneelAction()
    {
        var kneelers = SelectedKneelers();
        if (kneelers.Length == 0) return null;
        var kneeling = AllKneel(kneelers);
        return new CommandPanelAction(
            L(kneeling ? "ui.command.stand_up" : "ui.command.kneel"),
            "K",
            kneeling ? string.Empty : L("ui.command.kneel_detail"),
            true,
            ToggleKneel,
            CommandPanelAction.KneelIcon,
            Active: kneeling);
    }
}
