using Godot;

public partial class Main
{
    private string? _lightingConfigPath;
    private bool _rayTracingUnavailable;

    private void LoadLightingPreference()
    {
        // Studies and scripted scenes must be repeatable at any saved quality.
        if (GetType() != typeof(Main) || GetTree().CurrentScene != this || DisplayServer.GetName() == "headless" ||
            OS.GetCmdlineArgs().Any(arg => arg is "--script" or "-s")) return;

        RestoreLighting("user://lighting.cfg");
    }

    private void RestoreLighting(string path)
    {
        _lightingConfigPath = path;
        using var settings = new ConfigFile();
        if (settings.Load(_lightingConfigPath) != Error.Ok) return;
        var high = settings.GetValue("lighting", "high", false);
        var ultra = settings.GetValue("lighting", "ultra", false);
        if (ultra.VariantType == Variant.Type.Bool && ultra.AsBool()) SetUltraLighting(true);
        else if (high.VariantType == Variant.Type.Bool) SetHighLighting(high.AsBool());
    }

    private void ToggleLighting(bool compareUltra)
    {
        if (compareUltra) SetUltraLighting(!UltraLighting);
        else SetHighLighting(!HighLighting);
        ShowSettingsIndicator(lighting: true);

        if (_lightingConfigPath is null) return;
        using var settings = new ConfigFile();
        settings.SetValue("lighting", "high", HighLighting);
        settings.SetValue("lighting", "ultra", UltraLighting);
        var error = settings.Save(_lightingConfigPath);
        if (error != Error.Ok) GD.PushWarning($"Could not save the lighting preference ({error}).");
    }

    private string LightingLabel() => L(_rayTracingUnavailable ? "ui.hud.lighting_no_rt" :
        UltraLighting ? "ui.hud.lighting_ultra" : HighLighting ? "ui.hud.lighting_high" : "ui.hud.lighting_standard");

    private void CheckLighting()
    {
        if (!UltraLighting || _terrain is { RayTracingFailed: false }) return;
        SetHighLighting(true);
        _rayTracingUnavailable = true;
        ShowSettingsIndicator(lighting: true);
    }
}
