using System;
using Zenject;

public class PlayerDamageFeedbackPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [InjectOptional] private readonly IScreenDamageEffectService _damageEffect;

    public void Initialize()
    {
        _signalBus.Subscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    private void OnPieceRemovalPresented(PieceRemovalPresentedSignal signal)
    {
        if (_damageEffect == null) return;
        if (signal.Team != Team.White || signal.Mode != CaptureMode.Remove) return;

        _damageEffect.PlayDamagePulse(1f);
    }

    private void OnBattleReset(ForceBattleResetSignal signal)
    {
        _damageEffect?.Clear();
    }
}