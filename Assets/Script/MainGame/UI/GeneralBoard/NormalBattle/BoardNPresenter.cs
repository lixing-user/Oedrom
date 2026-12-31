using System;
using System.Collections;
using UnityEngine;
using Zenject;

public class BoardNPresenter : MonoBehaviour, IBattleEndStep
{
    [Inject] private ITutorialOverrideService _overrideService;
    [Inject] private SignalBus _signalBus;
    [Inject] private BattleContextHolder _battleContextHolder;
    [Inject] private IPieceDeploymentService _deploymentService;
    [Inject] private readonly IMoveCounterService _moveCounter;
    [Inject] private BattleEndSequencer _sequencer;

    private IBoardNView _view;


    #region 初始化&綁定
    void Start()
    {
        _view = GetComponent<IBoardNView>();

        _sequencer.Register(this);

        _signalBus.Subscribe<PieceSpawnedSignal>(OnCardPlaced);
        _signalBus.Subscribe<BattleResetCompletedSignal>(OnBattleResetCompleted);
        _signalBus.Subscribe<UndoAvailabilityChangedSignal>(OnUndoCompleted);

        if (_battleContextHolder.CurrentBattle == null)
        {
            Debug.Log("[BoardNPresenter] 偵測到無戰鬥上下文 (展演模式)，隱藏佈陣介面");
            _view.HideSetupPanel();
        }
        else 
        {
            _view.ShowSetupPanel();
            RefreshDeploymentInfo();
        }

        BindViewEvents();
    }
    void OnDestroy()
    {
        _sequencer.Unregister(this);

        _signalBus.Unsubscribe<PieceSpawnedSignal>(OnCardPlaced);
        _signalBus.Unsubscribe<BattleResetCompletedSignal>(OnBattleResetCompleted);
        _signalBus.Unsubscribe<UndoAvailabilityChangedSignal>(OnUndoCompleted);
        UnbindViewEvents();
    }

    private void BindViewEvents()
    {
        _view.OnArrangeRequest += OnArrangePieceRequest;
        _view.OnResetRequest += OnCleanupPieceRequest;
        _view.OnStartGameClicked += OnStartGameRequest;
        _view.OnUndoClicked += OnUndoRequest;
        _view.OnBackMainGameRequest += OnExitBattleRequest;
        _view.OnChaseBattleRequest += OnEngageCBRequest;
        _view.OnBackClicked += OnBackClicked;
        _view.OnCBSBackClicked += OnCBSBackClicked;
    }

    private void UnbindViewEvents()
    {
        _view.OnArrangeRequest -= OnArrangePieceRequest;
        _view.OnResetRequest -= OnCleanupPieceRequest;
        _view.OnStartGameClicked -= OnStartGameRequest;
        _view.OnUndoClicked -= OnUndoRequest;
        _view.OnBackMainGameRequest -= OnExitBattleRequest;
        _view.OnChaseBattleRequest -= OnEngageCBRequest;
        _view.OnBackClicked -= OnBackClicked;
        _view.OnCBSBackClicked -= OnCBSBackClicked;
    }
    #endregion

    #region 效果實作
    private void OnArrangePieceRequest()
    {
        Debug.Log("[BoardNPresenter] 發送自動佈陣 Signal");
        _signalBus.Fire<ArrangePieceRequestedSignal>();

        // 刷新佈陣資訊
        RefreshDeploymentInfo();
    }

    private void OnCleanupPieceRequest()
    {
        Debug.Log("[BoardNPresenter] 發送清除棋子 Signal");
        _signalBus.Fire<CleanUpPieceRequestedSignal>();

        // 刷新佈陣資訊
        RefreshDeploymentInfo();
    }

    private void OnStartGameRequest()
    {
        Debug.Log("[BoardNPresenter] 發送確認佈陣 Signal");
        _signalBus.Fire<DeploymentConfirmedSignal>();
        _view.HideSetupPanel();
    }

    private void OnUndoRequest()
    {
        Debug.Log("[BoardNPresenter] 發送悔棋 Signal");
        _signalBus.Fire<RequestTurnUndoSignal>();
    }

    private void OnCardPlaced(PieceSpawnedSignal signal)
    {
        // 每當有棋子被放置時，刷新佈陣資訊
        RefreshDeploymentInfo();
    }

    private void OnBattleResetCompleted()
    {
        if (_battleContextHolder.CurrentBattle == null)
        {
            Debug.LogWarning("[BoardNPresenter] 展演模式下收到重置信號，忽略 UI 顯示");
            return;
        }

        Debug.Log("[BoardNPresenter] 收到重置完成信號，重新顯示佈陣介面");
        _view.ShowSetupPanel();
        RefreshDeploymentInfo();
    }

    private void OnUndoCompleted(UndoAvailabilityChangedSignal signal)
    {
        Debug.Log($"[BoardNPresenter] 收到悔棋可用性變更信號，是否可用: {signal.CanUndo}");
        _view.SetUndoButtonInteractable(signal.CanUndo);
    }

    private void OnExitBattleRequest() 
    {
        Debug.Log("[BoardNPresenter] 發送切換場景 Signal");

        var sessionData = _battleContextHolder.CurrentBattle;
        if (sessionData == null)
        {
            Debug.LogError("[BoardNPresenter] 缺少戰鬥上下文！");
            return;
        }

        int winner = _battleContextHolder.BattleWinner.HasValue
            ? (int)_battleContextHolder.BattleWinner.Value
            : -1;

        _signalBus.Fire(new BattleResolveSignal(
            attackerId: sessionData.AttackerId,
            defenderId: sessionData.DefenderId)
            {
                AttackerType = sessionData.AttackerType,
                DefenderType = sessionData.DefenderType,
                AttackerTeam = sessionData.AttackerTeam,
                DefenderTeam = sessionData.DefenderTeam,
                AttackerPos = sessionData.AttackerPos,
                DefenderPos = sessionData.DefenderPos,
                WinnerTeam = winner,
                BattleType = sessionData.BattleType
            });
    }


    private void OnEngageCBRequest() 
    {
        Debug.Log("[BoardNPresenter] 發送切換場景 Signal");
        _signalBus.Fire(new ChangeBattleTypeSignal
        {
            NewBattleType = BattleType.Chase,
        });
    }

    private void OnBackClicked()
    {
        _sequencer.RequestClose(this);
    }

    private void OnCBSBackClicked()
    {
        _view.HideCBSScenePanel();
    }
    #endregion

    #region IBattleEndStep
    public int Order => BattleEndOrder.MGF;
    public TransitionSlot? Slot => TransitionSlot.BeforeMGF;

    // 沿用原本的防呆：沒有戰鬥上下文（展演模式）就不顯示
    public bool ShouldShow(BattleEndContext ctx) => _battleContextHolder.CurrentBattle != null;

    public void Show(BattleEndContext ctx)
    {
        _view.ShowMGFScenePanel();                 // 底層：返回主遊戲

        if (ShouldOfferChaseBattle(ctx))
        {
            Debug.Log("[BoardNPresenter] 符合追擊戰資格，CBS 疊在 MGF 上方");
            _view.ShowCBSScenePanel();             // 上層：追擊戰邀請
        }
    }

    public IEnumerator OnRevealed() { yield break; }

    // 出口是切場景或玩家自行關閉面板。它是計畫中的最後一個面板，Sequencer 不會等它
    public void Hide()
    {
        _view.HideCBSScenePanel();
        _view.HideMGFScenePanel();
    }

    public void ForceClose() => Hide();

    /// <summary>
    /// 原本在 ResolutionFlowStateS 判斷的條件，搬到這裡：
    /// 白方勝、非 Loot / Event 戰鬥、步數未耗盡。
    /// </summary>
    private bool ShouldOfferChaseBattle(BattleEndContext ctx)
    {
        if (ctx.Winner != Team.White) return false;

        // 與原本一致：沒有戰鬥上下文時 battleType 為 null，不會被排除
        var battleType = _battleContextHolder.CurrentBattle?.BattleType;
        if (battleType == BattleType.Loot || battleType == BattleType.Event) return false;

        return _moveCounter.IsWithinLimit();
    }
    #endregion

    private void RefreshDeploymentInfo()
    {
        // 1. 取得最新資料
        int currentCount = _deploymentService.GetDeployedPieceCount();
        int maxCount = _deploymentService.GetMaxDeploymentCount();

        // 2. 傳遞給 View 顯示
        _view.UpdateDeploymentInfo(currentCount, maxCount);
    }
}

/// <summary>
/// 請求佈陣 Signal
/// </summary>
public class ArrangePieceRequestedSignal { }

/// <summary>
/// 請求清除 Signal
/// </summary>
public class CleanUpPieceRequestedSignal { }