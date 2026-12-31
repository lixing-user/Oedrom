using System.Threading.Tasks;
using UnityEngine;
using Zenject;

/// <summary>
/// 重現「移動 N 手之後切換到戰術追擊模式,避免陷入僵局」的原始設計意圖。
///
/// 直接重用 IBoardStateSnapshot.FullMoveNumber(BoardStateSnapshotProvider 已經
/// 有現成實作),不需要另外維護一個移動次數計數器。這個 Router 本身取代
/// AIService 原本直接被綁定為 IAIService 的角色——實際對外的 IAIService
/// 應該綁這個類別,AIService(Stockfish 版)與 PriorityTacticalAI(戰術版)
/// 都改成內部被注入的具體型別。
///
/// 注意:PriorityTacticalAI 同時被綁成 IFallbackAIService /
/// ITacticalAdvisorService / IAIService(透過 BindInterfacesAndSelfTo),
/// 所以這裡注入到的實例,跟 AIService 內部拿到的 _fallbackAI /
/// _tacticalAdvisor 是同一個單例——獵手狀態(_currentHunterId)是共享、
/// 連續的,不會因為切換模式而重置。
/// </summary>
public class AIServiceRouter : IAIService
{
    private readonly int _switchToTacticalAfterFullMove;

    [Inject] private readonly AIService _stockfishAI;
    [Inject] private readonly PriorityTacticalAI _tacticalAI;
    [Inject] private readonly IBoardStateSnapshot _snapshot;

    public AIServiceRouter(int switchToTacticalAfterFullMove = 7)
    {
        _switchToTacticalAfterFullMove = switchToTacticalAfterFullMove;
    }

    public Task<AIMovement> ExecuteMoveAsync()
    {
        if (_snapshot.FullMoveNumber > _switchToTacticalAfterFullMove)
        {
            Debug.Log($"[AIServiceRouter] 已達第 {_snapshot.FullMoveNumber} 回合," +
                      "切換為戰術追擊引擎以避免陷入僵局。");
            return _tacticalAI.ExecuteMoveAsync();
        }

        return _stockfishAI.ExecuteMoveAsync();
    }
}