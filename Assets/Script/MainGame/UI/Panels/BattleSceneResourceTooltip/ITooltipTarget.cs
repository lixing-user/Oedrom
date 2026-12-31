using System;

public interface ITooltipTarget
{
    string Label { get; }
    string ValueText { get; }

    /// <summary>
    /// true 代表為 uGUI 目標（不受 IsPointerOverUI 阻擋）；
    /// false 代表為 3D 世界目標（滑鼠在 UI 上時會被阻擋）。
    /// </summary>
    bool IsUI { get; }

    bool IsHovered { get; }

    event Action<ITooltipTarget> OnHoverEntered;
    event Action<ITooltipTarget> OnHoverExited;
    event Action<ITooltipTarget> OnContentChanged;
}