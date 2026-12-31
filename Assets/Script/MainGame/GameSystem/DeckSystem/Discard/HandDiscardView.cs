using ChessPieceCardProduction;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HandDiscardView : MonoBehaviour
{
    [Header("General")]
    [SerializeField] private PanelView discardPanel;
    [SerializeField] private ButtonView confirmDiscardButton;

    [Header("Warning & Status")]
    [SerializeField] private TMP_Text warningText;        // 例：「手牌已超過上限（11/9），請選擇 2 張卡牌棄置」
    [SerializeField] private TMP_Text selectionCountText; // 例：「已選擇：1 / 2」

    [Header("Card Slots")]
    [SerializeField] private Transform slotsParent;
    [SerializeField] private HandDiscardCardSlot slotPrefab;

    private readonly List<HandDiscardCardSlot> _activeSlots = new();
    private readonly Stack<HandDiscardCardSlot> _pooledSlots = new();

    public event Action<CardID, bool> OnSlotToggled;
    public event Action OnConfirmClicked;

    private void Start()
    {
        if (confirmDiscardButton != null)
            confirmDiscardButton.OnClicked += HandleConfirmClicked;
    }

    private void OnDestroy()
    {
        if (confirmDiscardButton != null)
            confirmDiscardButton.OnClicked -= HandleConfirmClicked;

        foreach (var slot in _activeSlots)
        {
            if (slot != null)
                slot.OnToggleChanged -= HandleSlotToggled;
        }
        _activeSlots.Clear();
        _pooledSlots.Clear();
    }

    private void HandleConfirmClicked() => OnConfirmClicked?.Invoke();
    private void HandleSlotToggled(CardID cardId, bool isSelected) => OnSlotToggled?.Invoke(cardId, isSelected);

    public void SetupCardOptions(List<HandDiscardUIData> cards)
    {
        RecycleAllSlots();

        foreach (var cardData in cards)
        {
            HandDiscardCardSlot slot = AcquireSlot();
            slot.transform.SetParent(slotsParent, false);
            slot.transform.SetAsLastSibling();
            slot.Setup(cardData);
            slot.OnToggleChanged += HandleSlotToggled;
            slot.Show();

            _activeSlots.Add(slot);
        }

        if (slotsParent is RectTransform rt)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
    }

    public void SetWarningInfo(int currentHandCount, int maxHandSize, int requiredDiscardCount)
    {
        if (warningText != null)
        {
            warningText.text = $"手牌已超過上限（{currentHandCount}/{maxHandSize}），請選擇 {requiredDiscardCount} 張卡牌棄置";
        }
    }

    public void UpdateSelectionState(int selectedCount, int requiredDiscardCount)
    {
        if (selectionCountText != null)
        {
            selectionCountText.text = $"已選擇棄置：{selectedCount} / {requiredDiscardCount}";
        }

        // 選滿後鎖住未選卡牌，已選卡牌仍可點擊取消
        bool canSelectMore = selectedCount < requiredDiscardCount;
        foreach (var slot in _activeSlots)
        {
            slot.SetInteractable(slot.IsSelected || canSelectMore);
        }

        // 必須剛好選滿 requiredDiscardCount 張才能按下確認
        if (confirmDiscardButton != null)
        {
            confirmDiscardButton.SetInteractable(selectedCount == requiredDiscardCount);
        }
    }

    public void ShowPanel()
    {
        discardPanel?.Show();
    }

    public void HidePanel()
    {
        discardPanel?.Hide();
        RecycleAllSlots();
    }

    private HandDiscardCardSlot AcquireSlot()
    {
        if (_pooledSlots.Count > 0)
            return _pooledSlots.Pop();

        return Instantiate(slotPrefab, slotsParent);
    }

    private void RecycleAllSlots()
    {
        foreach (var slot in _activeSlots)
        {
            if (slot == null) continue;

            slot.OnToggleChanged -= HandleSlotToggled;
            slot.Hide();
            _pooledSlots.Push(slot);
        }
        _activeSlots.Clear();
    }
}