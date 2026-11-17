using Godot;
using Nago.Core;
using Nago.Cutscenes;

namespace Nago.Tests;

/// <summary>三阶段敲门在世界暂停时继续；取消清掉后续敲声、音乐及首声对白，下一次播放从单敲重新开始。</summary>
public partial class KnockPhaseCancellationTest : Node
{
    private bool _finished;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));
    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 20)
        {
            _finished = true;
            GD.PushError("KNOCK PHASE CANCELLATION FAILED: timed out.");
            GetTree().Quit(1);
        }
    }

    private async void Run()
    {
        try
        {
            var game = GetNode<GameRoot>("Game");
            game.World.Player.DebugInvincible = true;
            var cutscene = game.World.Areas["hall"].GetNode<PrincipalDoorCutscene>("Story/DoorCutscene");
            var music = cutscene.GetNode<AudioStreamPlayer>("Music");
            var door = cutscene.GetNode<AudioStreamPlayer>("DoorSound");
            var caption = cutscene.GetNode<CanvasLayer>("AmbientDialogue");
            music.Stream = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 44100, Data = new byte[793800] };
            cutscene.SpeechDelaySeconds = .1f;
            cutscene.KnockStartIntervalSeconds = .65f;
            var positions = new List<double>();
            void Record() => positions.Add(music.GetPlaybackPosition());
            cutscene.KnockPlayed += Record;
            using (var cancellation = new CancellationTokenSource())
            {
                Task playback = cutscene.PlayMusicAsync(game.Context, cancellation.Token);
                await Until(() => positions.Count >= 2);
                double third = (music.Stream.GetLength() - positions[0]) / 3;
                await Until(() => music.GetPlaybackPosition() >= positions[0] + third + .1);
                GetTree().Paused = true;
                int before = positions.Count;
                await Until(() => positions.Count >= before + 2);
                Require(music.Playing && !music.StreamPaused && door.Playing,
                    "Fast single knocks continue while the world is paused.");
                GetTree().Paused = false;
                await Until(() => positions.Count(position => position >= positions[0] + third * 2) >= 3);
                cancellation.Cancel();
                try { await playback; throw new InvalidOperationException("Cancellation must interrupt the active sequence."); }
                catch (OperationCanceledException) { }
                Require(!music.Playing && !door.Playing && !caption.Visible && !cutscene.IsProcessing(),
                    "Cancelling a triple burst stops audio, caption and phase scheduling.");
                int stoppedCount = positions.Count;
                await Frames(8);
                Require(positions.Count == stoppedCount, "Cancelled phase scheduler cannot trigger extra knocks.");
            }

            positions.Clear();
            using (var cancellation = new CancellationTokenSource())
            {
                Task playback = cutscene.PlayMusicAsync(game.Context, cancellation.Token);
                await Until(() => positions.Count >= 2);
                Require(Math.Abs(positions[1] - positions[0] - cutscene.KnockStartIntervalSeconds) < .06,
                    "Replaying after cancellation starts with single knocks, not the prior burst counter.");
                await Until(() => caption.Visible);
                cancellation.Cancel();
                try { await playback; throw new InvalidOperationException("Cancellation must interrupt the caption."); }
                catch (OperationCanceledException) { }
                Require(!caption.Visible && !music.Playing && !door.Playing && game.State.CanExplore,
                    "Cancelling the first response restores the scene without input ownership changes.");
            }
            cutscene.KnockPlayed -= Record;
            _finished = true;
            GD.Print("KNOCK PHASE CANCELLATION PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _finished = true;
            GD.PushError($"KNOCK PHASE CANCELLATION FAILED: {error}");
            GetTree().Quit(1);
        }
        finally { GetTree().Paused = false; }
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 900 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for knock phase.");
    }
    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
