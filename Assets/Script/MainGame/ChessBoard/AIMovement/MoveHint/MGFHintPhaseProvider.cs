using System;
using Zenject;

/// <summary>
/// MGF（MainGameField）專用的提示時機判斷。
/// </summary>
public class MGFHintPhaseProvider : IHintPhaseProvider, IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly ITurnManager _turnManager;
    [InjectOptional] private readonly TutorialStepRunner _tutorialRunner;
    [InjectOptional] private readonly ITutorialOverrideService _overrideService;
    [InjectOptional] private readonly TacticalRoutePresenter _routePresenter;

    private GamePhaseState _currentPhase = GamePhaseState.MainPhase1;


    public bool CanShowHint =>
        _turnManager != null &&
        _turnManager.CurrentTurn == Team.White &&
        (_currentPhase == GamePhaseState.MainPhase1 || _currentPhase == GamePhaseState.MovementPhase) &&
        (_tutorialRunner == null || !_tutorialRunner.IsRunning) &&
        (_overrideService == null || !_overrideService.IsFeatureLocked(FlowHintPhaseProvider.MoveHintFeatureKey)) &&
        (_routePresenter == null || !_routePresenter.IsActive);

    public void Initialize()
    {
        _signalBus.Subscribe<PhaseChangedSignal>(OnPhaseChanged);
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<PhaseChangedSignal>(OnPhaseChanged);
    }

    private void OnPhaseChanged(PhaseChangedSignal signal)
    {
        _currentPhase = signal.CurrentPhase;
    }
}