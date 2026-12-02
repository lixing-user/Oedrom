using DG.Tweening;
using UnityEngine;

public class PieceFacing : MonoBehaviour
{
    [Tooltip("要旋轉的「棋子底座」節點（通常是棋子本體的父節點）")]
    [SerializeField] private Transform _base;

    [Tooltip("要旋轉的「棋子本體」節點（不要指到底座）")]
    [SerializeField] private Transform _body;

    private void Awake()
    {
        if (_base == null || _body == null)
            Debug.LogWarning($"[PieceFacing] {name} 的 Base / Body 未指定，對應的旋轉會被略過");
    }

    /// <summary>設定前進方向：底座與本體一起轉到同一角度</summary>
    public void SetAdvanceYaw(float yaw, float duration = 0f)
    {
        RotateYaw(_base, yaw, duration);
        RotateYaw(_body, yaw, duration);
    }

    private static void RotateYaw(Transform t, float yaw, float duration)
    {
        if (t == null) return;
        t.DOKill(); // 只會殺掉這個子節點上的旋轉動畫，不影響根節點的移動/縮放
        var target = Quaternion.Euler(0f, yaw, 0f);
        if (duration <= 0f) t.rotation = target;
        else t.DORotateQuaternion(target, duration);
    }


    /// <summary>只讓本體面向目標，底座不動</summary>
    public void FaceTowards(Vector3 worldPos)
    {
        if (_body == null || !TryGetFlatDir(worldPos, out var dir)) return;
        _body.DOKill();
        _body.rotation = Quaternion.LookRotation(dir);
    }

    public Tween DOFaceTowards(Vector3 worldPos, float duration)
    {
        if (_body == null || !TryGetFlatDir(worldPos, out var dir)) return null;
        _body.DOKill();
        return _body.DORotateQuaternion(Quaternion.LookRotation(dir), duration);
    }

    // 只取水平方向，避免原本 LookAt 造成的俯仰傾斜
    private bool TryGetFlatDir(Vector3 worldPos, out Vector3 dir)
    {
        dir = worldPos - _body.position;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.0001f;
    }
}
