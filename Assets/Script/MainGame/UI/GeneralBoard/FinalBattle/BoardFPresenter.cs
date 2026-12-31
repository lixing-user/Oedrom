using System;
using System.Collections;
using UnityEngine;
using Zenject;

public class BoardFPresenter : MonoBehaviour, IBattleEndStep
{
    [Inject] private BattleEndSequencer _sequencer;
    [Inject] private SignalBus _signalBus;
    [Inject] private BattleContextHolder _battleContextHolder;
    [Inject] private IPieceDeploymentService _deploymentService;

    private IBoardFView _view;


    #region 初始化&綁定
    void Start()
    {
        _view = GetComponent<IBoardFView>();

        _signalBus.Subscribe<PieceSpawnedSignal>(OnCardPlaced);
        BindViewEvents();

        _view.ShowSetupPanel();
        RefreshDeploymentInfo();

        _sequencer.Register(this);
    }
    void OnDestroy()
    {
        _sequencer.Unregister(this);

        _signalBus.Unsubscribe<PieceSpawnedSignal>(OnCardPlaced);
        UnbindViewEvents();
    }

    private void BindViewEvents()
    {
        _view.OnArrangeRequest += OnArrangePieceRequest;
        _view.OnResetRequest += OnCleanupPieceRequest;
        _view.OnStartGameClicked += OnStartGameRequest;
        _view.OnBackMainGameRequest += OnBackToMGFRequest;
        _view.OnBackClicked += OnBackClicked;
    }

    private void UnbindViewEvents()
    {
        _view.OnArrangeRequest -= OnArrangePieceRequest;
        _view.OnResetRequest -= OnCleanupPieceRequest;
        _view.OnStartGameClicked -= OnStartGameRequest;
        _view.OnBackMainGameRequest -= OnBackToMGFRequest;
        _view.OnBackClicked -= OnBackClicked;
    }
    #endregion

    #region 效果實作
    private void OnArrangePieceRequest()
    {
        Debug.Log("[BoardNPresenter] 發送自動佈陣 Signal");
        _signalBus.Fire<ArrangePieceRequestedSignal>();

        RefreshDeploymentInfo();
    }

    private void OnCleanupPieceRequest()
    {
        Debug.Log("[BoardNPresenter] 發送清除棋子 Signal");
        _signalBus.Fire<CleanUpPieceRequestedSignal>();

        RefreshDeploymentInfo();
    }

    private void OnCardPlaced(PieceSpawnedSignal signal)
    {
        // 每當有棋子被放置時，刷新佈陣資訊
        RefreshDeploymentInfo();
    }

    private void OnStartGameRequest()
    {
        Debug.Log("[BoardNPresenter] 發送確認佈陣 Signal");
        _signalBus.Fire<DeploymentConfirmedSignal>();

        _view.HideSetupPanel();
    }

    private void OnBackToMGFRequest() 
    {
        Debug.Log("[BoardNPresenter] 發送切換場景 Signal");

        var sessionData = _battleContextHolder.CurrentBattle;
        if (sessionData == null)
        {
            Debug.LogError("[BoardNPresenter] 缺少戰鬥上下文！");
            return;
        }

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
                WinnerTeam = (int)_battleContextHolder.BattleWinner.Value,
                BattleType = sessionData.BattleType
            });
    }

    private void OnBackClicked()
    {
        _view.HideAllPanels();
    }
    #endregion

    #region IBattleEndStep
    public int Order => BattleEndOrder.MGF;
    public TransitionSlot? Slot => TransitionSlot.BeforeMGF;

    // 保留原行為：F 原本沒有戰鬥上下文的判斷，一律顯示
    public bool ShouldShow(BattleEndContext ctx) => true;

    public void Show(BattleEndContext ctx) => _view.ShowMGFScenePanel();

    public IEnumerator OnRevealed() { yield break; }

    // MGF 是終點，是計畫中的最後一個面板，Sequencer 不會等它
    public bool IsOpen => true;

    public void Hide() => _view.HideAllPanels();
    public void ForceClose() => Hide();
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