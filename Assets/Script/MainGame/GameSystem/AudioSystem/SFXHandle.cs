using UnityEngine;

/// <summary>
/// 一次音效播放的控制碼，用來在之後停止「那一次」播放（例如循環的雨聲）。
/// 內含播放序號：音效池的聲道被別的聲音搶走之後，舊控制碼會自動失效，不會誤停到別人的聲音。
/// </summary>
public readonly struct SfxHandle
{
    internal readonly int Index;    // 第幾個聲道
    internal readonly int Serial;   // 該聲道的第幾次播放（0 = 無效）

    internal SfxHandle(int index, int serial)
    {
        Index = index;
        Serial = serial;
    }

    public bool IsValid => Serial != 0;
}