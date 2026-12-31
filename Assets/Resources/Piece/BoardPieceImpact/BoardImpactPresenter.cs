using System;
using UnityEngine;
using Zenject;


public interface IBoardDustVfxPlayer
{
    void PlayLandingDust(Vector3 worldPos, float scale, bool isCapture);
}

public class BoardImpactPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly BoardContextId _myContextId;
    [Inject] private readonly IPieceViewRegistry _viewRegistry;
    [Inject] private readonly BoardImpactProfile _profile;

    [InjectOptional] private readonly ICameraShakeService _cameraShake;
    [InjectOptional] private readonly IBoardDustVfxPlayer _dustPlayer;

    private int _standbyLayer;

    public void Initialize()
    {
        _standbyLayer = LayerMask.NameToLayer("Standby");

        _signalBus.Subscribe<BoardPieceLandedSignal>(OnPieceLanded);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<BoardPieceLandedSignal>(OnPieceLanded);
        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    private void OnPieceLanded(BoardPieceLandedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;
        if (_profile == null) return;

        float force = _profile.CalculateForce(signal.PieceType, signal.MoveIntensity, signal.IsCapture);

        TriggerCameraShake(signal.PieceType, signal.IsCapture);
        TriggerDustVfx(signal.WorldPosition, force, signal.IsCapture);
        TriggerPieceShockwave(signal.WorldPosition, signal.PieceId, force);
    }

    private void OnBattleReset(ForceBattleResetSignal signal)
    {
        _cameraShake?.ClearAllShakes();
        foreach (var id in _viewRegistry.GetAllRegisteredIds())
        {
            _viewRegistry.GetView(id)?.KillImpactJolt();
        }
    }

    private void TriggerCameraShake(ChessPieceType pieceType, bool isCapture)
    {
        if (_cameraShake == null) return;

        Vector3 impulse = _profile.CalculateCameraShakeVelocity(pieceType, isCapture);
        _cameraShake.Shake(impulse);
    }

    private void TriggerDustVfx(Vector3 worldPos, float force, bool isCapture)
    {
        if (_dustPlayer == null) return;
        float scale = _profile.CalculateDustScale(force);
        _dustPlayer.PlayLandingDust(worldPos, scale, isCapture);
    }

    private void TriggerPieceShockwave(Vector3 epicenter, PieceID landedPieceId, float force)
    {
        float radius = _profile.ShockwaveRadius;
        if (radius <= 0.01f) return;

        // 限制震波力道倍率，避免重棋吃子時把棋子震飛太高
        float normalizedForce = Mathf.Clamp(force, 0.4f, 2.2f);

        foreach (var id in _viewRegistry.GetAllRegisteredIds())
        {
            if (id == null || id.Equals(landedPieceId)) continue;

            var view = _viewRegistry.GetView(id);
            if (!IsEligibleForShockwave(view)) continue;

            Vector3 offset = view.transform.position - epicenter;
            offset.y = 0f; // 震波以水平距離計算，相容高低地形
            float dist = offset.magnitude;
            if (dist > radius) continue;

            // 二次衰減：近處明顯跳起、遠處輕微震動
            float linearFalloff = 1f - (dist / radius);
            float falloff = linearFalloff * linearFalloff;
            if (falloff < _profile.MinEffectiveFalloff) continue;

            float height = _profile.MaxJoltHeight * falloff * normalizedForce;
            float tiltAngle = _profile.MaxTiltAngle * falloff * normalizedForce;
            float delay = dist * _profile.WaveDelayPerUnit;
            Vector3 pushDir = dist > 0.001f ? offset / dist : Vector3.forward;

            view.DOImpactJolt(height, tiltAngle, pushDir, _profile.JoltDuration, delay);
            Debug.Log($"[BoardImpact] 震波命中 {id} | dist={dist:F2}, delay={delay:F3}s, h={height:F3}, tilt={tiltAngle:F1}°");
        }
    }

    private bool IsEligibleForShockwave(PieceView view)
    {
        if (view == null || !view.gameObject.activeInHierarchy) return false;
        if (view.IsMoving) return false;
        if (view.IsCaptured()) return false;
        if (view.GetPosition() == null) return false;
        if (_standbyLayer >= 0 && view.gameObject.layer == _standbyLayer) return false;
        return true;
    }
}