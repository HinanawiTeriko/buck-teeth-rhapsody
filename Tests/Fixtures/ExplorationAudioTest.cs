using Godot;
using Nago.Audio;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;

namespace Nago.Tests;

/// <summary>验证全部音轨、实际动画循环与暂停、BGM 优先级和通过引擎混音捕获的距离／左右声道。</summary>
public partial class ExplorationAudioTest : Node
{
    private GameRoot _game = null!;
    private MonsterController _monster = null!;
    private MonsterAnimationAudio _monsterAudio = null!;
    private bool _finished;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));
    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 45)
        {
            _finished = true;
            GD.PushError("EXPLORATION AUDIO FAILED: timed out.");
            GetTree().Quit(1);
        }
    }

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.Death.ProcessMode = ProcessModeEnum.Disabled;
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            _game.ExplorationMusic.FadeSeconds = 0;
            _monster = _game.World.GetNode<MonsterController>("Monsters/MainMonster");
            _monsterAudio = _monster.GetNode<MonsterAnimationAudio>("AnimationAudio");
            await Frames(3);
            var playerAudio = _game.World.Player.GetNode<PlayerAnimationAudio>("AnimationAudio");
            foreach (Node parent in new Node[] { playerAudio, _monsterAudio, _game.ExplorationMusic })
                foreach (Node child in parent.GetChildren())
                {
                    AudioStream? stream = child switch { AudioStreamPlayer global => global.Stream, AudioStreamPlayer2D spatial => spatial.Stream, _ => null };
                    Require(stream != null && stream.GetLength() > 0 && stream switch
                    {
                        AudioStreamOggVorbis ogg => ogg.Loop,
                        AudioStreamMP3 mp3 => mp3.Loop,
                        _ => false,
                    }, "All eight requested clips decode and loop in engine-local resources.");
                }
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Normal,
                $"The starting dorm has normal exploration music and ignores the offstage monster: {_game.ExplorationMusic.CurrentState}.");
            Require(playerAudio.ActiveSound?.Name == "Idle" && playerAudio.ActiveSound.Playing, "Authored idle plays the assigned idle loop.");
            await Until(() => _game.World.Player.Sprite.Animation == _game.World.Player.SpecialIdleAnimation);
            await Frames(2);
            Require(playerAudio.ActiveSound?.Name == "SpecialIdle" && playerAudio.ActiveSound.Playing,
                "Authored special_idle switches to the breathing audio.");
            await Until(() => _game.World.Player.Sprite.Animation == _game.World.Player.IdleAnimation);
            await Frames(2);
            Require(playerAudio.ActiveSound?.Name == "Idle" && !playerAudio.GetNode<AudioStreamPlayer>("SpecialIdle").Playing,
                "The completed one-shot returns to idle audio without overlapping breathing.");
            Input.ActionPress("move_left");
            await Frames(6);
            Require(playerAudio.ActiveSound?.Name == "Walk" && playerAudio.ActiveSound.Playing, "Actual walking starts the compatible Vorbis walking loop.");
            AudioStreamPlayer walk = playerAudio.ActiveSound!;
            float start = walk.GetPlaybackPosition();
            await Frames(10);
            Require(walk.GetPlaybackPosition() > start, "A sustained animation advances audio without restarting it each frame.");
            Input.ActionPress("sprint");
            await Frames(3);
            Require(playerAudio.ActiveSound == null && !walk.Playing, "Player run does not keep the unrequested walk sound playing.");
            Input.ActionRelease("move_left");
            Input.ActionRelease("sprint");

            await _game.World.TravelAsync("corridor_1", "Initial");
            _game.World.Player.WarpTo(_game.World.CurrentArea.ProjectToGround(new Vector2(6000, 0)));
            _monster.RestartPatrolAtFirstMarker();
            _monster.SetPhysicsProcess(false);
            _monster.SetAreaContext("corridor_1");
            SetMonster(4000, false);
            await Frames(3);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Normal && _monsterAudio.ActiveSound == null,
                "A far same-floor patrol is outside the nearby music and hearing range.");
            SetMonster(2500, false);
            await Frames(3);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Alarm && _monsterAudio.ActiveSound?.Name == "Walk"
                && _monsterAudio.ActiveSound.Playing, "A nearby walk enables Wandering and the spatial patrol clip.");
            SetMonster(3100, false);
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Alarm, "The existing warning retains its distance hysteresis.");
            SetMonster(3400, false);
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Normal, "Leaving the warning margin restores Surrounding.");
            _game.World.Player.DebugInvincible = false;
            _monster.BeginScriptedPursuit(_game.World.Player, "corridor_1", _game.World.Player.GlobalPosition + new Vector2(1500, 0));
            SetMonster(1500, true);
            await Frames(3);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Anxious && _monsterAudio.ActiveSound?.Name == "Run",
                "Being locked onto overrides nearby music and run selects the running sound.");
            _monster.SetAreaContext("corridor_2");
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Anxious && _monsterAudio.ActiveSound == null,
                "Established pursuit retains anxious music while a different floor silences spatial footsteps.");
            _monster.Disengage();
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Normal,
                "After disengaging, a different-floor patrol does not trigger nearby music.");
            _game.World.Player.DebugInvincible = true;
            _monster.RestartPatrolAtFirstMarker();
            _monster.SetPhysicsProcess(false);
            _monster.SetAreaContext("corridor_1");
            SetMonster(1000, false);
            await Frames(2);

            // 剧情音乐先接管，结束后恢复当前危机状态；无需改动剧情资源中的循环属性。
            var story = _game.GetNode<AudioStreamPlayer>("DormSecret");
            story.Play();
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.None
                && !_game.ExplorationMusic.GetChildren().OfType<AudioStreamPlayer>().Any(track => track.Playing),
                "Active story music suppresses all three exploration tracks.");
            story.Stop();
            await Frames(2);
            Require(_game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.Alarm, "Story completion restores the current nearby state.");

            _game.World.Player.SetPhysicsProcess(false);
            _game.World.Player.Sprite.Play(_game.World.Player.IdleAnimation);
            await Frames(2);
            GetTree().Paused = true;
            await Frames(2);
            Require(playerAudio.ActiveSound!.StreamPaused && _monsterAudio.ActiveSound!.StreamPaused,
                "Paused animations pause their audio, while music is allowed to continue.");
            GetTree().Paused = false;
            await Frames(2);
            Require(!playerAudio.ActiveSound!.StreamPaused && !_monsterAudio.ActiveSound!.StreamPaused,
                "Resuming the world resumes the matching loops.");
            _monster.Sprite.Pause();
            await Frames(2);
            Require(_monsterAudio.ActiveSound!.StreamPaused, "A stopped patrol animation also pauses footsteps.");
            await VerifySpatialMix();

            // 死亡进入独占状态后不再让探索音效盖过死亡视频。
            Require(_game.State.TryAcquire(GameplayMode.Death, out IDisposable? death), "Acquire the isolated death state.");
            using (death)
            {
                await Frames(2);
                Require(playerAudio.ActiveSound == null && _monsterAudio.ActiveSound == null
                    && _game.ExplorationMusic.CurrentState == ExplorationMusic.MusicState.None,
                    "Death stops player/monster loops and exploration music.");
            }
            _finished = true;
            GD.Print("EXPLORATION AUDIO PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _finished = true;
            GD.PushError($"EXPLORATION AUDIO FAILED: {error}");
            GetTree().Quit(1);
        }
        finally
        {
            GetTree().Paused = false;
            Input.ActionRelease("move_left");
            Input.ActionRelease("sprint");
        }
    }

    private void SetMonster(float offset, bool running)
    {
        _monster.GlobalPosition = _game.World.Player.GlobalPosition + new Vector2(offset, 0);
        _monster.Sprite.Play(running ? _monster.RunAnimation : _monster.WalkAnimation);
    }

    private async Task VerifySpatialMix()
    {
        int bus = AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(bus, "AudioSpatialTest");
        using var capture = new AudioEffectCapture { BufferLength = 1.0f };
        AudioServer.AddBusEffect(bus, capture);
        AudioServer.SetBusMute(bus, true);
        AudioStreamPlayer2D sound = _monsterAudio.GetNode<AudioStreamPlayer2D>("Walk");
        string oldBus = sound.Bus;
        try
        {
            sound.Bus = "AudioSpatialTest";
            Vector2 left = await Measure(-900);
            Vector2 right = await Measure(900);
            Vector2 far = await Measure(2400);
            Require(left.X > left.Y * 1.2f && right.Y > right.X * 1.2f,
                $"The actual mixer pans left/right around the player: left={left}, right={right}.");
            Require(far.Length() < right.Length() * .6f,
                $"The actual mixer attenuates far footsteps: near={right}, far={far}.");
            GD.Print($"Spatial mix verified: left={left}, right={right}, far={far}.");
        }
        finally
        {
            sound.Bus = oldBus;
            AudioServer.RemoveBus(bus);
        }

        async Task<Vector2> Measure(float offset)
        {
            SetMonster(offset, false);
            await Frames(3);
            Require(Mathf.Abs(_monsterAudio.ListenerOffset - offset) < 1 && Mathf.Abs(_monsterAudio.GlobalPosition.Y - _game.World.Player.GlobalPosition.Y) < 1,
                "The projected audio source follows player-relative floor coordinates.");
            sound.Seek(1.0f);
            await Frames(4);
            capture.ClearBuffer();
            await Frames(18);
            Vector2[] samples = capture.GetBuffer(capture.GetFramesAvailable());
            Require(samples.Length > 0, "The audio server captures real mixed samples.");
            Vector2 energy = Vector2.Zero;
            foreach (Vector2 sample in samples) energy += sample * sample;
            return new Vector2(Mathf.Sqrt(energy.X / samples.Length), Mathf.Sqrt(energy.Y / samples.Length));
        }
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 900 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for authored animation.");
    }
    private async Task Frames(int count)
    {
        // 音频策略在 _Process 更新。启动的物理追帧可在一次 _Process 前发出多个 PhysicsFrame，须同时等普通帧。
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
