using System;
using Unity.VisualScripting;
using UnityEngine;
using Zenject;

[CreateAssetMenu(menuName = "Tutorial/Condition/Micro/WaitAnyPlayerMove")]
public class WaitAnyPlayerMoveCondition : MicroConditionSO
{
    // [NonSerialized] 非常重要，防止 ScriptableObject 的狀態在退出 Play Mode 後殘留
    [NonSerialized] private bool _hasMoved;

    [SerializeField] private Team _whichTeam;

    public override void OnStart(SceneGameActionContext context)
    {
        _hasMoved = false;

        // 透過 Context 取得 SignalBus (你需要確保 GameActionContext 裡有 SignalBus 的參考)
        if (context.SignalBus != null)
        {
            context.SignalBus.TryUnsubscribe<PieceMovedSignal>(OnPieceMoved);
            context.SignalBus.Subscribe<PieceMovedSignal>(OnPieceMoved);
        }
        else
        {
            Debug.LogError("[Tutorial] WaitAnyPlayerMoveCondition 找不到 SignalBus!");
        }
    }

    private void OnPieceMoved(PieceMovedSignal signal)
    {
        if (signal.Team == _whichTeam) _hasMoved = true;
    }

    public override bool IsConditionMet(SceneGameActionContext context) => _hasMoved;

    public override void OnExit(SceneGameActionContext context)
    {
        // 步驟結束時務必退訂，避免 Memory Leak 或影響到下一個教學步驟
        if (context.SignalBus != null)
        {
            context.SignalBus.Unsubscribe<PieceMovedSignal>(OnPieceMoved);
        }

        _hasMoved = false;
    }
}