using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

public interface ICameraShakeService
{
    /// <summary>全域震動強度倍率（0 = 關閉震動，供設定面板防 3D 暈使用）</summary>
    float GlobalIntensity { get; set; }

    /// <summary>使用預設方向（通常向下砸）觸發指定力道的震動</summary>
    void Shake(float force);

    /// <summary>指定方向與力道向量觸發震動（例如垂直重擊 vs 橫向頓挫）</summary>
    void Shake(Vector3 velocity);

    /// <summary>在指定世界座標發出震波（搭配 Listener 的距離衰減使用）</summary>
    void ShakeAt(Vector3 worldPosition, Vector3 velocity);

    /// <summary>立即清除所有進行中的震動（如重置戰鬥或轉場時）</summary>
    void ClearAllShakes();
}

[RequireComponent(typeof(CinemachineImpulseSource))]
public class CinemachineCameraShakeService : MonoBehaviour, ICameraShakeService
{
    [Header("元件參考（留空自動抓取）")]
    [SerializeField] private CinemachineImpulseSource _impulseSource;

    [Header("安全上限與防 3D 暈設定")]
    [Range(0f, 2f)]
    [SerializeField] private float _globalIntensity = 1f;
    [SerializeField] private float _maxForce = 1.5f;
    [Tooltip("兩次震動的最短間隔（秒），避免同幀多事件疊加造成劇烈晃動")]
    [SerializeField] private float _minInterval = 0.05f;

    private float _lastShakeTime = -999f;

    public float GlobalIntensity
    {
        get => _globalIntensity;
        set => _globalIntensity = Mathf.Clamp(value, 0f, 2f);
    }

    private void Awake()
    {
        if (_impulseSource == null)
            _impulseSource = GetComponent<CinemachineImpulseSource>();
    }

    public void Shake(float force)
    {
        if (!CanShake(force)) return;

        float clamped = Mathf.Min(force * _globalIntensity, _maxForce);
        _impulseSource.GenerateImpulseWithForce(clamped);
        _lastShakeTime = Time.unscaledTime;
    }

    public void Shake(Vector3 velocity)
    {
        float mag = velocity.magnitude;
        if (!CanShake(mag)) return;

        Vector3 scaled = Vector3.ClampMagnitude(velocity * _globalIntensity, _maxForce);
        _impulseSource.GenerateImpulseWithVelocity(scaled);
        _lastShakeTime = Time.unscaledTime;
    }

    public void ShakeAt(Vector3 worldPosition, Vector3 velocity)
    {
        float mag = velocity.magnitude;
        if (!CanShake(mag)) return;

        Vector3 scaled = Vector3.ClampMagnitude(velocity * _globalIntensity, _maxForce);
        _impulseSource.GenerateImpulseAtPositionWithVelocity(worldPosition, scaled);
        _lastShakeTime = Time.unscaledTime;
    }

    public void ClearAllShakes()
    {
        CinemachineImpulseManager.Instance.Clear();
    }

    private bool CanShake(float rawMagnitude)
    {
        if (_impulseSource == null) return false;
        if (_globalIntensity <= 0.001f || rawMagnitude <= 0.001f) return false;
        if (Time.unscaledTime - _lastShakeTime < _minInterval) return false;
        return true;
    }
}