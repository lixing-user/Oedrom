using UnityEngine;

[CreateAssetMenu(menuName = "Tutorial/Action/Micro/Release Random Event Suppression")]
public class ReleaseRandomEventSuppressionActionSO : MicroActionSO
{
    public override void Execute(SceneGameActionContext context)
    {
        var overrideService = context.Global.TutorialOverrideService;
        if (overrideService == null)
        {
            Debug.LogError("[ReleaseRandomEventSuppressionActionSO] 找不到 ITutorialOverrideService！");
            return;
        }

        overrideService.SetRandomEventSuppressed(false);
        Debug.Log("[Tutorial] 已解除隨機事件壓制，恢復正常隨機");
    }
}