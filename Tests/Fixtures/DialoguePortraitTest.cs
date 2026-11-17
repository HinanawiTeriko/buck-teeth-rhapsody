using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Dialogue;
using Nago.Inventory;
using Nago.Puzzles;

namespace Nago.Tests;

/// <summary>在真实对话宿主内验证表情切换、非角色文字、取消和道具／谜题叠层。</summary>
public partial class DialoguePortraitTest : Node
{
    private GameRoot _game = null!;
    private DialoguePortrait _portrait = null!;
    private Control _textPanel = null!;
    private RichTextLabel _text = null!;

    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            _portrait = _game.Dialogue.GetNode<DialoguePortrait>("DialogueBox/Portrait");
            _textPanel = _game.Dialogue.GetNode<Control>("DialogueBox/Panel");
            _text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
            // 自动截图时不接收用户窗口焦点带来的真实按键或鼠标；键盘推进另有专项验证。
            _game.Dialogue.SetProcessUnhandledInput(false);
            _game.Dialogue.GetNode<Control>("DialogueBox").MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled;
            await Frames(3);
            await CheckDialogue();
            await CheckReplacementAndCancellation();
            await CheckItemAndPuzzle();
            GD.Print("DIALOGUE PORTRAITS PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"DIALOGUE PORTRAITS FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckDialogue()
    {
        var data = new DialogueData
        {
            Lines =
            [
                new() { Speaker = "吴明视", Emotion = "平和", Text = "好了，出去上课吧。" },
                new() { Emotion = "疑惑", Text = "欸，以前……有这些色块吗？" },
                new() { Emotion = "紧张", Text = "……我可不想进去那地方。" },
                new() { Emotion = "应激", Text = "——！" },
                new() { Emotion = "苦笑", Text = "一个连学生课间吵闹都要管的老头，偏偏在这种事情上松得可怕。" },
                new() { Emotion = "感动（用悲哀的差分）", Text = "学姐、怎么连这个都写过……" },
                new() { Speaker = "小纸条", PortraitPolicy = DialogueLine.PortraitDisplay.KeepCurrent,
                    Text = "你学姐在她教室给你留了“大惊喜”哦。" },
                new() { PortraitPolicy = DialogueLine.PortraitDisplay.Hidden, Text = "（一个带密码锁的行李箱）" },
                new() { Emotion = "平和", Text = "（密码是什么呢）" },
                new() { Speaker = "角色A", Emotion = "应激", PortraitPolicy = DialogueLine.PortraitDisplay.Hidden,
                    Text = "走吧走吧……明天看她反应……" },
            ],
        };
        string?[] expected = ["平和", "疑惑", "紧张", "应激", "苦笑", "悲伤", "悲伤", null, "平和", null];
        Task<bool> play = _game.Dialogue.ShowAsync(data);
        for (int i = 0; i < data.Lines.Count; i++)
        {
            Require(_game.Dialogue.CurrentLineIndex == i && _text.Text == data.Lines[i].Text,
                $"The authored line and sequence are preserved: expected {i}/{data.Lines[i].Text}, got {_game.Dialogue.CurrentLineIndex}/{_text.Text}.");
            await CheckPortrait(expected[i], "dialogue-" + i);
            _game.Dialogue.Advance();
        }
        Require(await play && _game.State.CanExplore && !_portrait.Visible && _portrait.Texture == null,
            "Completing dialogue clears its portrait and restores exploration.");
    }

    private async Task CheckReplacementAndCancellation()
    {
        using var cancel = new CancellationTokenSource();
        var original = new DialogueLine { Emotion = "紧张", Text = "…谁？" };
        Task<bool> play = _game.Dialogue.ShowLinesAsync([original], cancel.Token);
        await CheckPortrait("紧张", "before-replace");
        Require(_game.Dialogue.SetCurrentLine(new DialogueLine { Speaker = "公告栏", PortraitPolicy = DialogueLine.PortraitDisplay.KeepCurrent,
                Text = "课堂守则：合唱音量必须大于110分贝" }),
            "Switching inspection captions replaces the complete line.");
        await CheckPortrait("紧张", "after-replace-with-rules");
        Require(original.Emotion == "紧张" && original.Text == "…谁？", "Playback does not modify shared dialogue data.");
        _game.Dialogue.SetCurrentLine(new DialogueLine { Emotion = "疑惑", Text = "欸，这是…？" });
        await CheckPortrait("疑惑", "replace-with-confused");
        _game.Dialogue.SetCurrentLine(new DialogueLine { Emotion = "未配置", Text = "测试未知表情" });
        await CheckPortrait(null, "unknown-emotion");
        _game.Dialogue.SetCurrentLine(new DialogueLine { Emotion = "苦笑", Text = "哼。" });
        cancel.Cancel();
        try { await play; throw new InvalidOperationException("Dialogue cancellation must propagate."); }
        catch (OperationCanceledException) { }
        Require(!_portrait.Visible && _portrait.Texture == null && _game.State.CanExplore
            && Mathf.IsEqualApprox(_textPanel.AnchorRight, 1), "Cancellation clears the portrait and restores the full text width.");
        Task<bool> read = _game.Dialogue.ShowLinesAsync([new DialogueLine
            { Speaker = "小纸条", PortraitPolicy = DialogueLine.PortraitDisplay.KeepCurrent, Text = "新的便签" }]);
        await CheckPortrait(null, "fresh-note-no-portrait");
        _game.Dialogue.Advance();
        await read;
    }

    private async Task CheckItemAndPuzzle()
    {
        ItemDefinition item = GD.Load<ItemDefinition>("res://Resources/Items/SheetMusicFragment.tres");
        var clue = new DialogueData { Lines = [new() { Emotion = "平和", Text = "在这里。" }] };
        Task<bool?> inspect = _game.ItemCloseUp.ShowOverlayAsync(item,
            token => _game.Dialogue.ShowOverItemAsync(clue, token), _game.State.Lifetime);
        Require(_game.ItemCloseUp.Visible && _game.ItemCloseUp.GetNode<TextureRect>("Artwork").Texture == item.CloseUpArtwork,
            "The item artwork remains in its existing close-up while the protagonist speaks.");
        await CheckPortrait("平和", "item-sheet-music");
        _game.Dialogue.Advance();
        Require(await inspect == true && !_portrait.Visible, "The item overlay clears its portrait on close.");

        Task<Nago.Contracts.PuzzleResult> puzzle = _game.Puzzles.OpenAsync(
            GD.Load<PackedScene>("res://Scenes/Puzzles/SuitcaseLock.tscn"), _game.Context, _game.State.Lifetime);
        await Until(() => _game.Dialogue.IsActive);
        Require(_text.Text == "（一个带密码锁的行李箱）", "The suitcase starts with the explicitly portrait-free inspection.");
        await CheckPortrait(null, "suitcase-no-portrait");
        _game.Dialogue.Advance();
        await Until(() => _text.Text == "（密码是什么呢）");
        await CheckPortrait("平和", "suitcase-calm");
        _game.Dialogue.Advance();
        await Until(() => !_game.Dialogue.IsActive);
        var suitcase = _game.Puzzles.GetNode<SuitcaseLock>("FullscreenContent/SuitcaseLock");
        using var confirm = new InputEventAction { Action = "interact", Pressed = true };
        suitcase._UnhandledInput(confirm);
        await Until(() => _game.Dialogue.IsActive);
        Require(_text.Text == "（好像不对…再想想吧）", "The wrong password keeps its authored hint.");
        await CheckPortrait("平和", "suitcase-incorrect");
        suitcase.Cancel();
        await puzzle;
        await Until(() => !_game.Dialogue.IsActive);
        Require(!_portrait.Visible && _game.State.CanExplore, "Cancelling the puzzle clears its portrait and input ownership.");
    }

    private async Task CheckPortrait(string? expected, string capture)
    {
        if (expected == null)
            Require(!_portrait.Visible && _portrait.Texture == null && Mathf.IsEqualApprox(_textPanel.AnchorRight, 1),
                "Non-character or expression-free text has no portrait and uses the authored text width.");
        else
        {
            Require(_portrait.IsVisibleInTree() && _portrait.Texture is AtlasTexture
                { Atlas: { } } atlas && atlas.Atlas.ResourcePath == $"res://Arts/Images/Players/players/{expected}.png",
                $"The displayed portrait uses the confirmed {expected} asset.");
            Require(_portrait.MouseFilter == Control.MouseFilterEnum.Ignore
                && _textPanel.AnchorRight < _portrait.AnchorLeft + .03f,
                $"The portrait leaves text and input controls accessible (filter={_portrait.MouseFilter}, panel={_textPanel.AnchorRight}, portrait={_portrait.AnchorLeft}).");
        }
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        _text.VisibleCharacters = -1;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        using Image image = GetViewport().GetTexture().GetImage();
        Require(image.SavePng(System.IO.Path.Combine(args[index + 1], capture + ".png")) == Error.Ok, "Save the rendered portrait view.");
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 240 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for dialogue presentation.");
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
