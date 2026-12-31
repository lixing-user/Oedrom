using UnityEngine;
using Zenject;

public interface IScreenDamageEffectService
{
    void PlayDamagePulse(float intensity = 1f);
    void Clear();
}

public class ScreenDamageEffectService : IScreenDamageEffectService
{
    [InjectOptional] private readonly IDamageVignetteView _view;

    private const float MinTriggerInterval = 0.08f; // 防同幀/連吃過度連閃

    private float _lastTriggerTime = -999f;


    public void PlayDamagePulse(float intensity = 1f)
    {
        if (_view == null) return;

        float now = Time.unscaledTime;
        if (now - _lastTriggerTime < MinTriggerInterval) return;
        _lastTriggerTime = now;

        float clamped = Mathf.Clamp(intensity, 0.1f, 2f);
        _view.PlayPulse(clamped);
    }

    public void Clear()
    {
        _view?.StopAndHide();
    }
}