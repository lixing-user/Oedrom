using System.Collections;
using UnityEngine;
using Zenject;

public class BoardCPresenter : MonoBehaviour, IBattleEndStep
{
    [Inject] private ITutorialOverrideService _overrideService;
    [Inject] private BattleEndSequencer _sequencer;
    [Inject] private SignalBus _signalBus;
    [Inject] private BattleContextHolder _battleContextHolder;
    [Inject] private readonly IMoveCounterService _moveCounter;

    private BoardCView _view;
    private bool _hasBattleStarted;


    void Start()
    {
        _view = GetComponent<BoardCView>();

        _signalBus.Subscribe<MoveCountChangedSignal>(OnMoveCountChanged);
        _signalBus.Subscribe<FlowChangedSignal>(OnFlowChanged);

        BindViewEvents();
        InitializeUIFromService();
        _sequencer.Register(this);
    }

    private void OnDestroy()
    {
        _sequencer.Unregister(this);

        _signalBus.TryUnsubscribe<MoveCountChangedSignal>(OnMoveCountChanged);
        _signalBus.TryUnsubscribe<FlowChangedSignal>(OnFlowChanged);

        UnbindViewEvents();
    }

    private void BindViewEvents()
    {
        _view.OnStartGameClicked += OnStartGameRequest;
        _view.OnBackMainGameRequest += OnExitBattleRequest;
    }
    private void UnbindViewEvents()
    {
        _view.OnStartGameClicked -= OnStartGameRequest;
        _view.OnBackMainGameRequest -= OnExitBattleRequest;
    }

    #region Event Handlers
    private void OnStartGameRequest()
    {
        Debug.Log("[BoardCPresenter] 開始遊戲按鈕被點擊，發送佈陣確認的 Signal");
        _hasBattleStarted = true;
        // 當玩家點擊開始遊戲按鈕時，發送開始遊戲的 Signal，再收起佈陣介面
        _signalBus.Fire<DeploymentConfirmedSignal>();
        _view.HideSetupPanel();

        // 按下開始遊戲後才生成 Token 並播放「插進去」入場動畫
        if (_moveCounter != null)
        {
            _view.InitializeTokens(_moveCounter.MaxMoves, playInsertAnim: true);
            _view.UpdateMovesDisplay(_moveCounter.CurrentMoves, _moveCounter.MaxMoves, animate: false);
        }
    }

    private void OnExitBattleRequest()
    {
        Debug.Log("[BoardC] 收到退出戰鬥請求，返回主遊戲...");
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
    #endregion

    #region IBattleEndStep
    public int Order => BattleEndOrder.MGF;
    public TransitionSlot? Slot => TransitionSlot.BeforeMGF;

    // 沒有戰鬥上下文（展演模式）就不顯示
    public bool ShouldShow(BattleEndContext ctx) => _battleContextHolder.CurrentBattle != null;

    public void Show(BattleEndContext ctx)
    {
        Debug.Log($"[BoardCPresenter] 戰鬥結束，勝利方: {ctx.Winner}，顯示返回主遊戲面板");
        _view.ShowMGFScenePanel();
    }

    public IEnumerator OnRevealed() { yield break; }

    // MGF 是終點，出口是切場景。它是計畫中的最後一個面板，Sequencer 不會等它
    public void Hide() => _view.HideMGFScenePanel();

    public void ForceClose() => Hide();
    #endregion

    private void InitializeUIFromService()
    {
        if (_moveCounter == null) return;

        _hasBattleStarted = false;
        _view.ClearTokens();
        _view.ShowSetupPanel();
    }

    private void OnFlowChanged(FlowChangedSignal signal)
    {
        // 若觸發戰鬥重置回到 Setup，清空 Token 等待下次按開始遊戲再插入
        if (signal.CurrentFlow == GameFlow.Setup)
        {
            _hasBattleStarted = false;
            _view.ClearTokens();
        }
    }

    private void OnMoveCountChanged(MoveCountChangedSignal signal)
    {
        if (!_hasBattleStarted) return;

        if (signal.Current == 0)
        {
            _view.InitializeTokens(signal.Max); // 遊戲剛開始，亮起所有 Token
        }

        _view.UpdateMovesDisplay(signal.Current, signal.Max);
    }
}
