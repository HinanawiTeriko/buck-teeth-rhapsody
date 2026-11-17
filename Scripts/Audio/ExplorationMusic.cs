using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;

namespace Nago.Audio;

/// <summary>探索 BGM 的优先级与短交叉淡化；索敌优先于同层附近怪物，剧情音乐和视频接管时让出。</summary>
public partial class ExplorationMusic : Node
{
    public enum MusicState { None, Normal, Alarm, Anxious }
    /// <summary>同层附近怪物的判定距离，使用统一楼层水平坐标。</summary>
    [Export(PropertyHint.Range, "1,10000,1,or_greater")] public float NearbyDistance { get; set; } = 3000;
    /// <summary>已经进入附近 BGM 后，怪物须额外远离此距离才回安全 BGM，避免在边界反复切歌。</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float DistanceHysteresis { get; set; } = 250;
    /// <summary>切换或让出剧情音频时的交叉淡化秒数；设 0 则立即切换。</summary>
    [Export(PropertyHint.Range, "0,3,0.05,or_greater")] public float FadeSeconds { get; set; } = 0.5f;
    /// <summary>这些预置剧情音乐播放器正在播放时，探索 BGM 淡出。路径相对本节点。</summary>
    [Export] public Godot.Collections.Array<NodePath> StoryMusicPaths { get; set; } = [];
    /// <summary>这些预置视频画面显示时让出音轨，即使视频暂时没有正式配音。</summary>
    [Export] public Godot.Collections.Array<NodePath> StoryPresentationPaths { get; set; } = [];

    private GameRoot? _game;
    private AudioStreamPlayer[] _tracks = [];
    private AudioStreamPlayer[] _storyMusic = [];
    private CanvasItem[] _storyPresentations = [];
    private float[] _gains = [0, 0, 0];
    private float[] _volumes = [];
    /// <summary>当前请求的 BGM 状态。淡化期间旧曲可短暂保留到音量归零。</summary>
    public MusicState CurrentState { get; private set; }

    public override void _Ready()
    {
        _tracks = [GetNode<AudioStreamPlayer>("Normal"), GetNode<AudioStreamPlayer>("Alarm"), GetNode<AudioStreamPlayer>("Anxious")];
        _volumes = _tracks.Select(track => track.VolumeLinear).ToArray();
        foreach (AudioStreamPlayer track in _tracks)
        {
            track.Stream = LoopingAudio.Prepare(track.Stream);
            track.VolumeLinear = 0;
        }
        _storyMusic = StoryMusicPaths.Select(path => GetNode<AudioStreamPlayer>(path)).ToArray();
        _storyPresentations = StoryPresentationPaths.Select(path => GetNode<CanvasItem>(path)).ToArray();
    }

    internal void Bind(GameRoot game) => _game = game;

    public override void _ExitTree()
    {
        foreach (AudioStreamPlayer track in _tracks) LoopingAudio.Release(track);
        _game = null;
    }

    public override void _Process(double delta)
    {
        if (_game == null) return;
        CurrentState = SelectMusic();
        float step = FadeSeconds <= 0 ? 1 : Mathf.Max(0, (float)delta) / FadeSeconds;
        for (int i = 0; i < _tracks.Length; i++)
        {
            AudioStreamPlayer track = _tracks[i];
            _gains[i] = Mathf.MoveToward(_gains[i], (int)CurrentState == i + 1 ? 1 : 0, step);
            track.VolumeLinear = _volumes[i] * _gains[i];
            if (_gains[i] > 0 && !track.Playing && track.Stream != null) track.Play();
            else if (_gains[i] == 0 && track.Playing) track.Stop();
        }
    }

    private MusicState SelectMusic()
    {
        if (_game!.State.Mode == GameplayMode.Death || _storyMusic.Any(sound => sound.Playing)
            || _storyPresentations.Any(view => view.IsVisibleInTree())) return MusicState.None;
        bool nearby = false;
        float limit = NearbyDistance + (CurrentState is MusicState.Alarm or MusicState.Anxious ? DistanceHysteresis : 0);
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is not MonsterController monster || monster.IsAwaitingScriptedPursuit) continue;
            // 已建立的追击／过门跟随直到脱战才结束；玩家先跨层不等于已摆脱索敌。
            if (MonsterProximity.IsPursuing(_game.World, monster)) return MusicState.Anxious;
            if (!MonsterProximity.TryGetOffset(_game.World, monster, out float offset)) continue;
            nearby |= Mathf.Abs(offset) <= limit;
        }
        return nearby ? MusicState.Alarm : MusicState.Normal;
    }
}
