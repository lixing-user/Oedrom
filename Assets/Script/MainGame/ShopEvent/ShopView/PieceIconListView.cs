using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PieceIconListView : MonoBehaviour
{
    [SerializeField] private Image _iconPrefab;
    [SerializeField] private RectTransform _container;   // 掛 LayoutGroup 的那個物件

    private readonly List<Image> _icons = new();

    public void SetIcons(IReadOnlyList<Sprite> sprites)
    {
        while (_icons.Count < sprites.Count)
            _icons.Add(Instantiate(_iconPrefab, _container));

        for (int i = 0; i < _icons.Count; i++)
        {
            bool inUse = i < sprites.Count;
            _icons[i].gameObject.SetActive(inUse);       // 停用的子物件不會參與排版
            if (!inUse) continue;

            _icons[i].sprite = sprites[i];
            _icons[i].enabled = sprites[i] != null;
        }
        LayoutRebuilder.MarkLayoutForRebuild(_container);
    }
}