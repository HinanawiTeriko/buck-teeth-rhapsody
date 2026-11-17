using Godot;
using Nago.Actors;
using Nago.Contracts;
using Nago.Core;

namespace Nago.Audio;

/// <summary>玩家固定的三路动画音效。每次切换才开始播放；同一动画持续时沿用循环进度。</summary>
public partial class PlayerAnimationAudio : Node
{
    private PlayerController _player = null!;
    private GameState? _state;
    private AudioStreamPlayer[] _sounds = [];
    /// <summary>当前选择的动画音效节点；玩家 run 没有指定音频时为空。</summary>
    public AudioStreamPlayer? ActiveSound { get; private set; }

    public override void _Ready()
    {
        _player = GetParent<PlayerController>();
        _sounds = [GetNode<AudioStreamPlayer>("Walk"), GetNode<AudioStreamPlayer>("SpecialIdle"), GetNode<AudioStreamPlayer>("Idle")];
        foreach (AudioStreamPlayer sound in _sounds) sound.Stream = LoopingAudio.Prepare(sound.Stream);
    }

    internal void Bind(GameState state) => _state = state;

    public override void _ExitTree()
    {
        foreach (AudioStreamPlayer sound in _sounds) LoopingAudio.Release(sound);
        ActiveSound = null;
        _state = null;
    }

    public override void _Process(double delta)
    {
        if (_state == null || _player.Sprite == null) return;
        AnimatedSprite2D sprite = _player.Sprite;
        AudioStreamPlayer? chosen = sprite.Animation == _player.WalkAnimation ? _sounds[0]
            : sprite.Animation == _player.SpecialIdleAnimation ? _sounds[1]
            : sprite.Animation == _player.IdleAnimation ? _sounds[2] : null;
        if (_player.IsHidden || _state.Mode == GameplayMode.Death) chosen = null;
        ActiveSound = chosen;
        foreach (AudioStreamPlayer sound in _sounds)
        {
            if (sound != chosen) { if (sound.Playing) sound.Stop(); continue; }
            bool paused = GetTree().Paused || _state.Mode == GameplayMode.Transition || !sprite.IsPlaying();
            if (!sound.Playing && !paused && sound.Stream != null) sound.Play();
            sound.StreamPaused = paused;
        }
    }
}
