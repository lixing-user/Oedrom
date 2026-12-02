using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using Zenject;

public enum ShopSection { Buy, Sell, Repair }

public class ShopCameraControler : MonoBehaviour
{
    [Header("Live Camera")]
    [Tooltip("唯一的 CinemachineCamera。Position Control / Rotation Control 都設為 None，由本腳本移動它的 Transform。")]
    [SerializeField] private CinemachineCamera _liveCamera;
    [SerializeField] private int _livePriority = 20;

    [Header("Orbit")]
    [Tooltip("環繞中心（放在三個區域大致圍繞的點）。")]
    [SerializeField] private Transform _orbitCenter;

    [Header("Section Anchors (只借用 Transform)")]
    [SerializeField] private Transform _buyAnchor;
    [SerializeField] private Transform _sellAnchor;
    [SerializeField] private Transform _repairAnchor;

    [Header("Transition")]
    [SerializeField] private float _duration = 1.2f;
    [SerializeField] private AnimationCurve _curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    /// <summary>鏡頭抵達目標區域時觸發（中途被新的切換打斷則不會觸發）。</summary>
    public event Action<ShopSection> OnSectionArrived;

    private Coroutine _routine;

    private void Start()
    {
        _liveCamera.Priority = _livePriority;

        // 一開始直接站在 Buy 區
        var anchor = GetAnchor(ShopSection.Buy);
        _liveCamera.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
    }

    public void MoveToSection(ShopSection section)
    {
        if (_routine != null) StopCoroutine(_routine);
        _routine = StartCoroutine(OrbitTo(section));
    }

    private IEnumerator OrbitTo(ShopSection section)
    {
        Transform cam = _liveCamera.transform;
        Transform target = GetAnchor(section);
        Vector3 center = _orbitCenter.position;

        // 永遠從「攝影機現在的位置」出發，所以連點按鈕、移動到一半改目標都能順接
        Vector3 from = cam.position - center;
        Vector3 to = target.position - center;

        float yawFrom = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg;
        float yawTo = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float yawDelta = Mathf.DeltaAngle(yawFrom, yawTo);     // 走較短的那段弧

        float radiusFrom = new Vector2(from.x, from.z).magnitude;
        float radiusTo = new Vector2(to.x, to.z).magnitude;

        Quaternion rotFrom = cam.rotation;
        float duration = Mathf.Max(_duration, 0.01f);

        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            float k = _curve.Evaluate(t);

            float yaw = (yawFrom + yawDelta * k) * Mathf.Deg2Rad;
            float radius = Mathf.Lerp(radiusFrom, radiusTo, k);
            float height = Mathf.Lerp(from.y, to.y, k);

            Vector3 pos = center + new Vector3(Mathf.Sin(yaw) * radius, height, Mathf.Cos(yaw) * radius);
            cam.SetPositionAndRotation(pos, Quaternion.Slerp(rotFrom, target.rotation, k));

            yield return null;
        }

        cam.SetPositionAndRotation(target.position, target.rotation);
        _routine = null;
        OnSectionArrived?.Invoke(section);
    }

    private Transform GetAnchor(ShopSection section)
    {
        switch (section)
        {
            case ShopSection.Buy: return _buyAnchor;
            case ShopSection.Sell: return _sellAnchor;
            default: return _repairAnchor;
        }
    }
}
