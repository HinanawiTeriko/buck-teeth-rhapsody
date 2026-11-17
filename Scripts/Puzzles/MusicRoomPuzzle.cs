using System.Buffers.Binary;
using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Puzzles;

/// <summary>踩亮当前提示的琴键，完成后循环重放四音。校长室电脑使用同一组音名。</summary>
public partial class MusicRoomPuzzle : Node2D
{
    public const string SolvedFlag = "story.music_room_205.phrase_solved";
    private const float FloorApproachDistance = 96f;
    private const string PitchNames = "CDEFGAB";
    private static readonly double[] Frequencies = [261.63, 293.66, 329.63, 349.23, 392, 440, 493.88];

    [Export] public int[] NoteSequence { get; set; } = [1, 3, 5, 7];
    [Export] public DialogueData Arrival { get; set; } = null!;
    [Export] public DialogueData Introduction { get; set; } = null!;
    [Export] public DialogueData AfterKeys { get; set; } = null!;

    private Polygon2D[] _keys = [];
    private AudioStreamWav[] _tones = [];
    private AudioStreamPlayer _audio = null!;
    private InteractionContext? _context;
    private bool _presenting;
    private bool _introRead;
    private bool _afterKeysRead;
    private int _standingKey = -1;
    private int _progress;
    private int _replayIndex;
    private double _replayDelay;
    private float _floorLeft;
    private float _floorRight;

    public string ComputerPassword => new(NoteSequence.Select(note => PitchNames[note - 1]).ToArray());

    public override void _Ready()
    {
        _keys = GetNode<Node2D>("Keys").GetChildren().OfType<Polygon2D>().ToArray();
        if (_keys.Length != PitchNames.Length || NoteSequence.Length != 4 || NoteSequence.Any(note => note < 1 || note > _keys.Length))
            throw new InvalidOperationException("Music room requires seven keys and four scale degrees between 1 and 7.");
        float[] keyEdges = _keys.SelectMany(key => key.Polygon.Select(point => ToLocal(key.ToGlobal(point)).X)).ToArray();
        _floorLeft = keyEdges.Min();
        _floorRight = keyEdges.Max();
        _audio = GetNode<AudioStreamPlayer>("PianoSound");
        _tones = Frequencies.Select(CreateTone).ToArray();
        Highlight(-1);
    }

    internal Vector3I CaptureProgress() => new(_progress, _introRead ? 1 : 0, _afterKeysRead ? 1 : 0);

    internal void RestoreProgress(Vector3I progress)
    {
        _progress = Math.Clamp(progress.X, 0, NoteSequence.Length);
        _introRead = progress.Y != 0;
        _afterKeysRead = progress.Z != 0;
    }

    internal void Bind(InteractionContext context)
    {
        _context = context;
        context.Game.World.AreaChanged += OnAreaChanged;
    }

    public override void _ExitTree()
    {
        if (_context is { } context && GodotObject.IsInstanceValid(context.Game.World))
            context.Game.World.AreaChanged -= OnAreaChanged;
    }

    private void OnAreaChanged(string areaId, int floor, string displayName)
    {
        if (areaId == "room_205") return;
        _standingKey = -1;
        _audio.Stop();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_context is not { } context || !context.State.CanExplore || context.Game.Interactions.IsExecuting
            || context.CurrentArea.AreaId != "room_205" || _presenting) return;

        Vector2 position = context.Player.GlobalPosition;
        if (!_introRead)
        {
            float x = ToLocal(position).X;
            if (x >= _floorLeft - FloorApproachDistance && x <= _floorRight + FloorApproachDistance)
                _ = PresentAsync(() => _introRead = true, Arrival, Introduction);
            return;
        }

        if (_progress < NoteSequence.Length)
        {
            int nextKey = NoteSequence[_progress] - 1;
            if (!_keys[nextKey].Visible) Highlight(nextKey);
            int current = Array.FindIndex(_keys, key => Geometry2D.IsPointInPolygon(key.ToLocal(position), key.Polygon));
            if (current >= 0 && current != _standingKey)
            {
                Play(current);
                if (current == nextKey) AdvanceSequence();
            }
            _standingKey = current;
            return;
        }

        if (!_afterKeysRead)
        {
            _ = PresentAsync(() =>
            {
                _afterKeysRead = true;
                context.State.SetFlag(SolvedFlag);
            }, AfterKeys);
            return;
        }

        Replay(delta);
    }

    private void AdvanceSequence()
    {
        _progress++;
        if (_progress < NoteSequence.Length)
        {
            Highlight(NoteSequence[_progress] - 1);
            return;
        }

        _replayDelay = 0.9;
        Highlight(-1);
    }

    private void Replay(double delta)
    {
        _replayDelay -= delta;
        if (_replayDelay > 0) return;
        int key = NoteSequence[_replayIndex] - 1;
        Highlight(key);
        Play(key);
        _replayIndex = (_replayIndex + 1) % NoteSequence.Length;
        _replayDelay = _replayIndex == 0 ? 1.1 : 0.48;
    }

    private void Highlight(int index)
    {
        for (int i = 0; i < _keys.Length; i++) _keys[i].Visible = i == index;
    }

    private void Play(int key)
    {
        _audio.Stream = _tones[key];
        _audio.Play();
    }

    private async Task PresentAsync(Action onRead, params DialogueData[] dialogues)
    {
        var context = _context!;
        CancellationToken token = context.Lifetime;
        _presenting = true;
        try
        {
            foreach (DialogueData dialogue in dialogues)
                if (!await context.Dialogue.ShowAsync(dialogue, token)) return;
            onRead();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            _presenting = false;
        }
    }

    private static AudioStreamWav CreateTone(double frequency)
    {
        // 短衰减音色作为原型，音高与黑板上的 C–B 对应。
        const int sampleRate = 32000;
        const int sampleCount = sampleRate / 2;
        byte[] pcm = new byte[sampleCount * sizeof(short)];
        for (int i = 0; i < sampleCount; i++)
        {
            double time = (double)i / sampleRate;
            double phase = time * frequency * Math.Tau;
            double envelope = Math.Min(time * 200, 1) * Math.Exp(-10 * time) * (1 - (double)i / sampleCount);
            double wave = Math.Sin(phase) + 0.22 * Math.Sin(phase * 2) + 0.08 * Math.Sin(phase * 3);
            short sample = (short)(wave * envelope * 18000);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * sizeof(short)), sample);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = sampleRate, Data = pcm };
    }
}
