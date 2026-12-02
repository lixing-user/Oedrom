using System;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

public class EnemyTurnStateN : IGameFlowState
{
    private readonly GameFlowStateMachine _flowMachine;
    private readonly DiContainer _container;

    private GameFlowModel _gameModel;
    private IFlowPresentation _presentation;
    private IFlowFacade _flowFacade;
    private IAIService _aiService;
    private IMoveExecutionStrategyFactory _strategyFactory;
    private IMoveModeService _moveModeService;
    private SignalBus _signalBus;

    private const int PostMoveDelayMs = 400;

    public EnemyTurnStateN(GameFlowStateMachine gameFlowStateMachine, DiContainer container)
    {
        _flowMachine = gameFlowStateMachine;
        _container = container;
    }

    public void OnEnter(GameFlowStateMachine machine)
    {
        Debug.Log("[EnemyTurnState] 進入敵方回合");

        // 解析 AI 服務
        _aiService = _container.TryResolve<IAIService>();
        _strategyFactory = _container.TryResolve<IMoveExecutionStrategyFactory>();
        _moveModeService = _container.TryResolve<IMoveModeService>();
        _gameModel = _container.TryResolve<GameFlowModel>();
        _presentation = _container.TryResolve<IFlowPresentation>();
        _signalBus = machine.GetSignalBus();
        _flowFacade = machine.GetFlowFacade();

        _flowFacade.DisableAllInput();

        if (_aiService == null)
        {
            Debug.LogError("[EnemyTurnState] IAIService 未找到！");
            // 無法執行 AI，直接回到玩家回合
            _flowMachine.ChangeState(GameFlow.Resolution);
            return;
        }

        // 直接執行 AI 邏輯
        _ = ExecuteAITurnAsync();
    }

    private async Task ExecuteAITurnAsync()
    {
        try
        {
            // 先等「敵方回合」橫幅播完，玩家才看得到現在是誰的回合。
            // 放在所有分支之前，這樣提早結束的路徑（例如 skip_turn、AI 失敗）也會先看到橫幅。
            if (_presentation != null)
                await _presentation.WaitUntilBannersIdleAsync();

            // 等待期間狀態可能已被切走，切走就不要再繼續，
            // 否則 OnExit 之後 _aiService 已是 null，會出錯。
            if (!IsStillEnemyTurn()) return;

            Debug.Log("[EnemyTurnStateS] AI 開始運算...");

            // 1. 等待 AI 引擎給出答案
            AIMovement result = await _aiService.ExecuteMoveAsync();

            // AI 運算也是 await，期間狀態同樣可能被切走
            if (!IsStillEnemyTurn()) return;

            if (!result.IsSuccess)
            {
                if (result.Status == AIMovementStatus.NoLegalMoves)
                {
                    Debug.Log("[EnemyTurnStateS] 收到 NoLegalMoves 狀態。AI 無法移動（已被將死或逼和），準備進入結算階段。");
                    _gameModel.IsEnemyStuck = true; // 設定 AI 被困住的旗標，結算階段會根據這個旗標來處理勝負
                }
                else
                {
                    // 真正的異常才報 Error
                    Debug.LogError($"[EnemyTurnStateS] AI 行動發生系統錯誤: {result.ErrorMessage}");
                }
                // 失敗也必須交給結算階段處理，避免狀態機卡死
                _flowMachine.ChangeState(GameFlow.Resolution);
                return;
            }

            // 2. === 直接使用策略執行移動，不發送信號 ===
            // 取得當前的移動模式（例如 Direct 或 Setup）
            var currentMode = _moveModeService.CurrentMode;

            // 從工廠拿取對應的策略
            var strategy = _strategyFactory.GetStrategy(currentMode);

            // 執行移動
            strategy.ExecuteMove(result.PieceId, result.From, result.To);

            Debug.Log($"[EnemyTurnStateS] AI 移動執行完畢: {result.From} -> {result.To}");

            // 等棋子動畫播完（目前是固定時間，見 PostMoveDelayMs），再切換狀態。
            await Task.Delay(PostMoveDelayMs);
            if (!IsStillEnemyTurn()) return;

            HandleTurnEnd();
        }
        catch (Exception e)
        {
            Debug.LogException(e);

            // 出錯也要交給結算階段，避免狀態機卡死（已經被切走就不要再切一次）
            if (IsStillEnemyTurn())
                _flowMachine.ChangeState(GameFlow.Resolution);
        }
    }

    /// <summary>
    /// await 回來之後，狀態機可能已經切到別的狀態了，用這個確認「現在還是不是敵方回合」。
    /// </summary>
    private bool IsStillEnemyTurn()
    {
        return _flowMachine.CurrentFlow == GameFlow.EnemyTurn;
    }


    private void HandleTurnEnd()
    {
        // 玩家回合所有階段完成，切換到敵方回合
        Debug.Log("[EnemyTurnStateS] AI 動作完成，進入結算與路由階段");
        _flowMachine.ChangeState(GameFlow.Resolution);
    }

    public void OnExit(GameFlowStateMachine machine)
    {
        _aiService = null;
    }
}
