using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;
using Nago.World;

namespace Nago.Audio;

/// <summary>怪物预置的两路 2D 动画音效，以玩家为听点，用楼层水平距离驱动引擎衰减和左右声道。</summary>
public partial class MonsterAnimationAudio : Node2D
{
    /// <summary>同层声音最远可听距离，单位为世界像素；超过距离或不同层时停止。</summary>
    [Export(PropertyHint.Range, "1,10000,1,or_greater")] public float HearingDistance { get; set; } = 3000;
    /// <summary>距离衰减指数，1 为线性衰减，数值越大远处越轻。</summary>
    [Export(PropertyHint.Range, "0.1,4,0.1")] public float Attenuation { get; set; } = 1;
    /// <summary>引擎左右声道偏移强度；以玩家的 AudioListener2D 为中心。</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float PanningStrength { get; set; } = 1;

    private MonsterController _monster = null!;
    private WorldController? _world;
    private GameState? _state;
    private AudioStreamPlayer2D[] _sounds = [];
    public AudioStreamPlayer2D? ActiveSound { get; private set; }
    /// <summary>当前声源相对玩家的楼层水平偏移，负数为左，正数为右。</summary>
    public float ListenerOffset { get; private set; }

    public override void _Ready()
    {
        _monster = GetParent<MonsterController>();
        _sounds = [GetNode<AudioStreamPlayer2D>("Walk"), GetNode<AudioStreamPlayer2D>("Run")];
        foreach (AudioStreamPlayer2D sound in _sounds) sound.Stream = LoopingAudio.Prepare(sound.Stream);
    }

    internal void Bind(WorldController world, GameState state) { _world = world; _state = state; }

    public override void _ExitTree()
    {
        foreach (AudioStreamPlayer2D sound in _sounds) LoopingAudio.Release(sound);
        ActiveSound = null;
        _world = null;
        _state = null;
    }

    public override void _Process(double delta)
    {
        if (_world == null || _state == null || _monster.Sprite == null) return;
        float offset = 0;
        bool audible = _state.Mode != GameplayMode.Death && MonsterProximity.TryGetOffset(_world, _monster, out offset);
        // 逻辑世界的房间与走廊可能重叠，声源只能放到玩家听点的投影位置，不能直接用怪物世界 Y。
        ListenerOffset = audible ? offset : 0;
        audible &= Mathf.Abs(ListenerOffset) < HearingDistance;
        GlobalPosition = _world.Player.GlobalPosition + new Vector2(ListenerOffset, 0);
        AnimatedSprite2D sprite = _monster.Sprite;
        AudioStreamPlayer2D? chosen = !audible ? null : sprite.Animation == _monster.WalkAnimation ? _sounds[0]
            : sprite.Animation == _monster.RunAnimation ? _sounds[1] : null;
        ActiveSound = chosen;
        foreach (AudioStreamPlayer2D sound in _sounds)
        {
            sound.MaxDistance = Mathf.Max(1, HearingDistance);
            sound.Attenuation = Mathf.Max(0.1f, Attenuation);
            sound.PanningStrength = PanningStrength;
            if (sound != chosen) { if (sound.Playing) sound.Stop(); continue; }
            bool paused = GetTree().Paused || _state.Mode == GameplayMode.Transition || !sprite.IsPlaying();
            if (!sound.Playing && !paused && sound.Stream != null) sound.Play();
            sound.StreamPaused = paused;
        }
    }
}
