using UnityEngine;

public enum LockOp { NoChange, Lock, Unlock }
public static class TutorialInputFeatureKeys
{
    public const string BoardInput = "BoardInput";
    public const string CardInput = "CardInput";
}

[CreateAssetMenu(fileName = "LockBoardInputAction", menuName = "Tutorial/Action/LockBoardInput")]
public class LockBoardInputAction : MicroActionSO
{
    [SerializeField] private LockOp boardInput = LockOp.Lock;
    [SerializeField] private LockOp cardInput = LockOp.Lock;

    public override void Execute(SceneGameActionContext context)
    {
        var svc = context.Global.TutorialOverrideService;
        Apply(svc, TutorialInputFeatureKeys.BoardInput, boardInput);
        Apply(svc, TutorialInputFeatureKeys.CardInput, cardInput);
    }

    private static void Apply(ITutorialOverrideService svc, string key, LockOp op)
    {
        switch (op)
        {
            case LockOp.Lock: svc.LockFeature(key); break;
            case LockOp.Unlock: svc.UnlockFeature(key); break;
        }
    }
}