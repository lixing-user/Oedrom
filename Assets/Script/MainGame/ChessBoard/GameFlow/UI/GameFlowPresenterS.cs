using UnityEngine;
using Zenject;


public class GameFlowPresenterS : MonoBehaviour
{
    [Header("流程演出設定（依場景區分）")]
    [Tooltip("NormalBattle / FinalBattle 勾選；ChaseBattle / EscapeBattle 取消勾選（無佈陣階段）")]
    [SerializeField] private bool _hasSetupPhase = true;
    [Tooltip("開戰時是否先播放「遊戲開始！」橫幅；取消勾選則直接播放「你的回合」")]
    [SerializeField] private bool _showGameStartPopup = true;

    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly FlowTextLocalization _flowText;
    [Inject] private ITurnManager _turnManager;

    private GameFlowViewS _view;

    private Team _currentTeam = Team.White;
    private GameFlow _currentFlow = GameFlow.Setup;


    #region Unity Lifecycle
    private void Awake()
    {
        SubscribeToSignals();

        _view = this.GetComponent<GameFlowViewS>();
        if (_view == null)
        {
            Debug.LogError("[GameStatePresenter] 找不到 GameStateView！");
        }
    }

    private void Start()
    {
        InitializeUIState();
    }

    private void OnDestroy()
    {
        UnsubscribeFromSignals();
    }

    private void InitializeUIState()
    {
        if (_view == null) return;

        // 無佈陣階段的場景（Chase / Escape），初始狀態文字直接顯示「你的回合」而非「佈陣階段」
        GameFlow initialDisplayFlow = _hasSetupPhase ? _currentFlow : GameFlow.PlayerTurn;

        string turnText = _flowText.GetTurnText(_turnManager.CurrentTurn);
        string flowText = _flowText.GetFlowText(_currentFlow);
        _view.UpdateTurnState(_turnManager.CurrentTurn, turnText);
        _view.UpdateFlowState(_currentFlow, flowText);
    }
    #endregion

    #region Signal Subscription
    private void SubscribeToSignals()
    {
        _signalBus.Subscribe<TurnChangedSignal>(OnTurnChanged);
        _signalBus.Subscribe<FlowChangedSignal>(OnFlowChanged);
        _signalBus.Subscribe<GameStartedSignal> (OnGameStarted);
    }
    private void UnsubscribeFromSignals()
    {
        _signalBus.Unsubscribe<TurnChangedSignal>(OnTurnChanged);
        _signalBus.Unsubscribe<FlowChangedSignal>(OnFlowChanged);
        _signalBus.Unsubscribe<GameStartedSignal> (OnGameStarted);
    }
    #endregion

    #region Signal Handlers
    private void OnGameStarted(GameStartedSignal signal)
    {
        if (!_showGameStartPopup) return;

        _view.ShowTransitionPopup(
            _flowText.GetText("game_start"),
            FlowTransitionType.TurnChange
        );
    }

    private void OnTurnChanged(TurnChangedSignal signal)
    {
        _currentTeam = signal.CurrentTurn;

        _view.UpdateTurnState(signal.CurrentTurn, _flowText.GetTurnText(signal.CurrentTurn));
        _view.ShowTransitionPopup(
            _flowText.GetTurnPopupText(signal.CurrentTurn),
            FlowTransitionType.TurnChange);
    }

    private void OnFlowChanged(FlowChangedSignal signal)
    {
        _currentFlow = signal.CurrentFlow;

        // 無佈陣階段的場景：略過 Setup 狀態的文字更新與彈窗
        if (!_hasSetupPhase && signal.CurrentFlow == GameFlow.Setup) return;

        string flowText = _flowText.GetFlowText(signal.CurrentFlow);
        _view.UpdateFlowState(signal.CurrentFlow, flowText);

        if (ShowFlowPopup(signal.CurrentFlow))
        {
            _view.ShowTransitionPopup(flowText, FlowTransitionType.TurnChange);
        }
    }
    #endregion

    #region Helper Methods
    private bool ShowFlowPopup(GameFlow phase) => _hasSetupPhase && phase == GameFlow.Setup;
    #endregion
}
