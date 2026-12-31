using UnityEngine;

[CreateAssetMenu(menuName = "QuestSystem/Actions/Macro/PlayTutorialSequence")]
public class PlayTutorialSequenceAction : MacroActionSO
{
    public string SequenceId;
    public TutorialStep[] Steps; // 放入具體的微觀步驟

    [Tooltip("若此 Action 與切換場景動作同幀執行，勾選此項強制寫入跨場景暫存，不依賴 IsTransitioning 時序")]
    public bool DeferToNextScene = false;

    public override void Execute(ProjectGameActionContext context)
    {
        bool shouldDefer = DeferToNextScene ||
            (context.SceneTransitionTracker != null && context.SceneTransitionTracker.IsTransitioning);

        if (shouldDefer)
        {
            if (context.PendingTutorialContext != null)
            {
                context.PendingTutorialContext.SetPendingSequence(SequenceId, Steps);
                Debug.Log($"[Action] 已將微觀教學 '{SequenceId}' 放入 PendingTutorialContext 跨場景排程。");
            }
            else
            {
                Debug.LogError($"[Action] PendingTutorialContext 為 null，無法排程跨場景教學 '{SequenceId}'！");
            }
        }
        else
        {
            context.SignalBus.Fire(new PlayTutorialSequenceSignal
            {
                SequenceId = SequenceId,
                Steps = Steps
            });
            Debug.Log($"[Action] 直接發射即時訊號 PlayTutorialSequenceSignal: '{SequenceId}'（非跨場景排程）。");
        }
    }
}