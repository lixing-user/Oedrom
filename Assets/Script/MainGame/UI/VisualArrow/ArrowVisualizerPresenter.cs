using System.Collections.Generic;
using UnityEngine;

public interface IArrowVisualizerPresenter
{
    ParabolicArrowView SpawnArrow(Vector3 startWorldPos, Vector3 endWorldPos);
    void ClearAllArrows();
}

public class ArrowVisualizerPresenter : MonoBehaviour, IArrowVisualizerPresenter
{
    [Header("箭頭設定")]
    [SerializeField] private ParabolicArrowView _arrowPrefab;

    [Tooltip("箭頭生成時的父物件，決定箭頭屬於哪個場景。留空則使用此元件所在的物件")]
    [SerializeField] private Transform _arrowRoot;

    private List<ParabolicArrowView> _activeArrows = new List<ParabolicArrowView>();

    public ParabolicArrowView SpawnArrow(Vector3 startWorldPos, Vector3 endWorldPos)
    {
        if (_arrowPrefab == null) return null;

        Transform parent = _arrowRoot != null ? _arrowRoot : transform;

        var arrow = Instantiate(_arrowPrefab, startWorldPos, Quaternion.identity, parent);
        arrow.Setup(startWorldPos, endWorldPos);
        _activeArrows.Add(arrow);

        return arrow;
    }

    public void ClearAllArrows()
    {
        foreach (var arrow in _activeArrows)
        {
            if (arrow != null) Destroy(arrow.gameObject);
        }
        _activeArrows.Clear();
    }
}
