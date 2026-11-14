using Godot;

namespace Nago.UI;

/// <summary>区域切换使用的固定全屏遮罩，仅插值已有 ColorRect 的透明度。</summary>
public partial class TransitionOverlay : CanvasLayer
{
    /// <summary>单次淡入或淡出的秒数；0 表示立即设置目标透明度，便于测试。</summary>
    [Export] public double FadeDuration { get; set; } = 0.16;
    private ColorRect _curtain = null!;

    /// <summary>取得固定遮罩并清为透明，避免启动时遮住游戏。</summary>
    public override void _Ready()
    {
        _curtain = GetNode<ColorRect>("Curtain");
        Clear();
    }

    /// <summary>
    /// 从当前透明度过渡到 alpha（调用方使用 0～1）。每个绘制逻辑帧更新，取消时由调用方负责 Clear。
    /// 本类没有并发队列，正常调用通过 WorldController 的独占切换模式串行进行。
    /// </summary>
    public async Task FadeToAsync(float alpha, CancellationToken cancellationToken)
    {
        _curtain.Visible = true;
        float start = _curtain.Color.A;
        double elapsed = 0;
        while (elapsed < FadeDuration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            elapsed += GetProcessDeltaTime();
            // 归一化进度夹在 0～1 之间，防止末帧超过时长而插值越界。
            Color color = _curtain.Color;
            color.A = Mathf.Lerp(start, alpha, (float)Math.Clamp(elapsed / FadeDuration, 0, 1));
            _curtain.Color = color;
        }
        // 精确写入终值；零时长也走此处，不依赖循环执行。
        Color final = _curtain.Color;
        final.A = alpha;
        _curtain.Color = final;
        _curtain.Visible = alpha > 0;
    }

    /// <summary>在完成、取消或异常后恢复透明，并隐藏节点以结束遮挡。</summary>
    public void Clear()
    {
        if (!GodotObject.IsInstanceValid(_curtain)) return;
        _curtain.Color = new Color(0.04f, 0.05f, 0.06f, 0);
        _curtain.Visible = false;
    }
}
