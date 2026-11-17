using Godot;

namespace Nago.Dialogue;

/// <summary>单条台词内容，可作为 DialogueData 的子资源在编辑器中配置。</summary>
[Tool, GlobalClass]
public partial class DialogueLine : Resource
{
    /// <summary>按情绪换图、保留同段对白已有立绘，或明确隐藏立绘。</summary>
    public enum PortraitDisplay { FromEmotion, KeepCurrent, Hidden }

    /// <summary>文案配表中的稳定台词标识；手写台词可留空。</summary>
    [Export] public string LineId { get; set; } = "";
    /// <summary>文案指定的情绪，供立绘和演出读取。</summary>
    [Export] public string Emotion { get; set; } = "";
    /// <summary>环境文字可保留已有立绘；录音及明确无立绘的提示使用 Hidden。</summary>
    [Export] public PortraitDisplay PortraitPolicy { get; set; } = PortraitDisplay.FromEmotion;
    /// <summary>说话人名称；留空时显示主角吴明视。</summary>
    [Export] public string Speaker { get; set; } = "";
    /// <summary>台词颜色；全透明表示沿用对话框的默认文字颜色。</summary>
    [Export] public Color TextColor { get; set; } = Colors.Transparent;
    /// <summary>只在需要行内格式的台词中启用 BBCode。</summary>
    [Export] public bool UseBbcode { get; set; }
    /// <summary>实际展示的多行正文。</summary>
    [Export(PropertyHint.MultilineText)] public string Text { get; set; } = "";
}
