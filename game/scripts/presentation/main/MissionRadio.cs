using Godot;

/// <summary>
/// The mission briefing as a radio call. A voice reads it, and the words stand near the top of the screen until it is
/// over and then fade. Nothing stops for it and it takes no clicks. Without a recording the words come alone.
/// </summary>
public partial class MissionRadio : PanelContainer
{
    internal const string BusName = "Radio";
    private const float QuietStart = 0.8f;
    private const float ClickSeconds = 0.28f;
    private const float AfterVoice = 1.6f;
    private const float FadeIn = 0.25f;
    private const float FadeOut = 1.4f;
    // Somebody who only reads needs about this long.
    private const float LettersPerSecond = 16.0f;
    private const float ShortestSeconds = 4.0f;

    private readonly Label _words = new();
    private readonly AudioStreamPlayer _voice = new() { Bus = BusName };
    private readonly AudioStreamPlayer _noise = new() { Bus = BusName };
    // Nobody hears a game without a screen, and Godot reports an error when it quits in the middle of a sound.
    internal static bool Audible => DisplayServer.GetName() != "headless";
    /// <summary>The voice is about to come on, or still talking.</summary>
    public bool IsTalking => IsProcessing() && _time < ClickSeconds + _voiceSeconds + 0.6f;

    private float _time;
    private float _voiceSeconds;
    private float _fadeAt;
    private int _step;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", GetThemeStylebox("panel", "Panel"));
        _words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _words.HorizontalAlignment = HorizontalAlignment.Center;
        _words.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_words);
        TuneIn();
        AddChild(_voice);
        AddChild(_noise);
        SetProcess(false);
    }

    public void ApplyUiScale(float uiScale, Vector2 viewportSize)
    {
        var width = Mathf.Min(760.0f * uiScale, viewportSize.X - (48.0f * uiScale));
        AnchorLeft = AnchorRight = 0.5f;
        AnchorTop = AnchorBottom = 0.0f;
        OffsetLeft = width * -0.5f;
        OffsetRight = width * 0.5f;
        OffsetTop = OffsetBottom = 104.0f * uiScale;
        _words.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(20.0f * uiScale));
        _words.CustomMinimumSize = new Vector2(width - GetThemeStylebox("panel").GetMinimumSize().X, 0.0f);
        FitToWords();
    }

    // A wrapping label only knows its height once it has its width.
    private void FitToWords()
    {
        _words.Size = new Vector2(_words.CustomMinimumSize.X, 0.0f);
        ResetSize();
    }

    public void Transmit(string words, AudioStream? voice)
    {
        Silence();
        if (words.Length == 0) return;
        _words.Text = words;
        _voice.Stream = voice;
        _voiceSeconds = (float)(voice?.GetLength() ?? 0);
        _fadeAt = Mathf.Max(ClickSeconds + _voiceSeconds + AfterVoice, Mathf.Max(ShortestSeconds, words.Length / LettersPerSecond));
        _time = -QuietStart;
        FitToWords();
        SetProcess(true);
    }

    public void Silence()
    {
        _voice.Stop();
        _noise.Stop();
        _step = 0;
        Visible = false;
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        // Loading a mission makes one very long frame. It must not eat the start of the call.
        _time += Mathf.Min((float)delta, 0.1f);
        if (_step == 0 && _time >= 0)
        {
            Visible = true;
            // The line stays open under the voice and clicks shut behind it.
            _noise.Stream = Static(ClickSeconds, _voiceSeconds);
            if (Audible) _noise.Play();
            _step = 1;
        }
        if (_step == 1 && _time >= ClickSeconds)
        {
            if (Audible && _voice.Stream != null) _voice.Play();
            _step = 2;
        }
        var strength = Mathf.Min(_time / FadeIn, 1 - (_time - _fadeAt) / FadeOut);
        Modulate = Colors.White with { A = Mathf.Clamp(strength, 0, 1) };
        if (_time >= _fadeAt + FadeOut) Silence();
    }

    // A small speaker: no lows, no highs, a little overdriven.
    internal static void TuneIn()
    {
        if (AudioServer.GetBusIndex(BusName) >= 0) return;
        AudioServer.AddBus();
        var bus = AudioServer.BusCount - 1;
        AudioServer.SetBusName(bus, BusName);
        AudioServer.AddBusEffect(bus, new AudioEffectHighPassFilter { CutoffHz = 420, Db = AudioEffectFilter.FilterDB.Filter12Db });
        AudioServer.AddBusEffect(bus, new AudioEffectDistortion { Mode = AudioEffectDistortion.ModeEnum.Overdrive, Drive = 0.22f, PreGain = 4, PostGain = -4 });
        AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter { CutoffHz = 3000, Db = AudioEffectFilter.FilterDB.Filter12Db });
        // The filters take most of a voice's loudness with them.
        AudioServer.AddBusEffect(bus, new AudioEffectAmplify { VolumeDb = 8 });
        AudioServer.AddBusEffect(bus, new AudioEffectHardLimiter { CeilingDb = -3 });
    }

    // A burst as the line opens, a faint hiss while somebody talks, and a shorter burst as it closes.
    internal static AudioStreamWav Static(float click, float voiceSeconds)
    {
        const int rate = 22050;
        const float tail = 0.18f;
        var shut = click + voiceSeconds + 0.12f;
        var total = voiceSeconds > 0 ? shut + tail : click;
        var random = new Random(7);
        var data = new byte[(int)(total * rate) * 2];
        for (var i = 0; i < data.Length / 2; i++)
        {
            var at = i / (float)rate;
            var level = voiceSeconds > 0 ? 0.018f : 0.0f;
            if (at < click) level += 0.3f * MathF.Pow(1 - at / click, 2);
            else if (voiceSeconds > 0 && at > shut) level = 0.24f * MathF.Pow(1 - (at - shut) / tail, 2);
            var sample = (short)((random.NextSingle() * 2 - 1) * level * short.MaxValue);
            data[i * 2] = (byte)(sample & 0xff);
            data[i * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }
        return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate };
    }
}
