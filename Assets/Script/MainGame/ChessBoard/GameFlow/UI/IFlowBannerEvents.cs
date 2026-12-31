using System;

/// <summary>
/// 流程提示 Banner 的播放事件：在 View 從佇列取出並實際開始播放動畫時觸發，
/// 讓音訊層與視覺時間軸精準對齊。
/// </summary>
public interface IFlowBannerEvents
{
    event Action<FlowTransitionType> OnBannerPlayed;
}