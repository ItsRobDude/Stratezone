using Godot;

/// <summary>
/// The woman on the radio who calls out what the alert list shows. She says one thing at a time, the most important
/// first, and keeps quiet about anything she only just said. Whatever has to wait too long is old news and stays unsaid.
/// </summary>
public partial class Dispatcher : Node
{
    private const float Click = 0.1f;
    private const float PauseBetweenCalls = 1.5f;
    // Longer than one call and the pause after it, or the second most important thing never gets said.
    private const float StillNews = 5.0f;
    // One fight sets off several warnings. The biggest one says it for all of them.
    private const float SameFight = 10.0f;

    // The most important first, with the seconds before she says the same thing again.
    private static readonly (string Line, float Quiet, bool IsAttack)[] Calls =
    [
        ("commander_under_attack", 10, true),
        ("base_under_attack", 15, true),
        ("extractor_under_attack", 15, true),
        ("power_offline", 12, false),
        ("building_under_attack", 15, true),
        ("unit_under_attack", 20, true),
        ("enemy_spotted", 20, false),
        ("enemy_building_spotted", 20, false),
        ("bridge_collapsed", 5, false),
        ("bridge_repaired", 5, false),
        ("upgrade_complete", 5, false),
        ("construction_complete", 5, false),
        ("repair_complete", 10, false),
        ("training_complete", 10, false)
    ];

    private readonly AudioStreamPlayer _voice = new() { Bus = MissionRadio.BusName };
    private readonly AudioStreamPlayer _noise = new() { Bus = MissionRadio.BusName };
    private readonly AudioStream[][] _recordings = new AudioStream[Calls.Length][];
    private readonly int[] _timesSaid = new int[Calls.Length];
    private readonly float[] _reportedAt = new float[Calls.Length];
    private readonly float[] _quietUntil = new float[Calls.Length];
    private float _time;
    private float _freeAt;
    private bool _aboutToSpeak;

    /// <summary>Somebody else is talking on the radio.</summary>
    public Func<bool> LineIsTaken { get; init; } = () => false;

    public override void _Ready()
    {
        MissionRadio.TuneIn();
        AddChild(_voice);
        AddChild(_noise);
        for (var call = 0; call < Calls.Length; call++)
        {
            // Every call has one or more versions, so she doesn't repeat herself word for word.
            var versions = new List<AudioStream>();
            string path;
            while (ResourceLoader.Exists(path = $"res://assets/audio/voice/en/voice.dispatch.{Calls[call].Line}.{versions.Count + 1}.wav"))
                versions.Add(GD.Load<AudioStream>(path));
            _recordings[call] = versions.ToArray();
        }
        Silence();
    }

    public void Report(string line)
    {
        var call = Array.FindIndex(Calls, call => call.Line == line);
        if (call >= 0 && _time >= _quietUntil[call]) _reportedAt[call] = _time;
    }

    public void Silence()
    {
        _voice.Stop();
        _noise.Stop();
        _aboutToSpeak = false;
        _time = _freeAt = 0;
        Array.Fill(_reportedAt, float.NegativeInfinity);
        Array.Fill(_quietUntil, 0);
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        if (_aboutToSpeak && _time >= _freeAt)
        {
            _aboutToSpeak = false;
            if (MissionRadio.Audible) _voice.Play();
            _freeAt = _time + (float)_voice.Stream.GetLength() + PauseBetweenCalls;
        }
        if (_time < _freeAt || LineIsTaken()) return;
        for (var call = 0; call < Calls.Length; call++)
            if (_time - _reportedAt[call] <= StillNews && _recordings[call].Length > 0)
            {
                Say(call);
                return;
            }
    }

    private void Say(int call)
    {
        _voice.Stream = _recordings[call][_timesSaid[call]++ % _recordings[call].Length];
        _noise.Stream = MissionRadio.Static(Click, (float)_voice.Stream.GetLength());
        if (MissionRadio.Audible) _noise.Play();
        _aboutToSpeak = true;
        _freeAt = _time + Click;
        Hush(call, Calls[call].Quiet);
        if (!Calls[call].IsAttack) return;
        for (var lesser = call + 1; lesser < Calls.Length; lesser++)
            if (Calls[lesser].IsAttack) Hush(lesser, SameFight);
    }

    private void Hush(int call, float seconds)
    {
        _reportedAt[call] = float.NegativeInfinity;
        _quietUntil[call] = Mathf.Max(_quietUntil[call], _time + seconds);
    }
}
