using System.Collections;
using UnityEngine;

public enum TransitionSlot { BeforeResult, BeforeReward, BeforeMGF }

public class BattleEndTransitionSet : MonoBehaviour
{
    [SerializeField] private TransitionImageView _beforeResult;
    [SerializeField] private TransitionImageView _beforeReward;
    [SerializeField] private TransitionImageView _beforeMGF;

    /// <summary>
    /// 該 slot 沒指定 image 時回傳 null，呼叫端視為「不播過場，直接換面板」。
    /// </summary>
    public ITransitionPlayer Get(TransitionSlot slot)
    {
        TransitionImageView view = slot switch
        {
            TransitionSlot.BeforeResult => _beforeResult,
            TransitionSlot.BeforeReward => _beforeReward,
            _ => _beforeMGF,
        };

        // 用具體型別比較：Unity 的 == 才認得「未指定 / 已銷毀」的假 null，
        // 轉成介面之後就失去這個判斷了
        return view != null ? view : null;
    }

    public void CancelAll()
    {
        if (_beforeResult != null) _beforeResult.Cancel();
        if (_beforeReward != null) _beforeReward.Cancel();
        if (_beforeMGF != null) _beforeMGF.Cancel();
    }
}