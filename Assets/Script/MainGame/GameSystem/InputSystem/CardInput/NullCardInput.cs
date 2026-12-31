using ChessPieceCardProduction;
using System;
using UnityEngine;
using UnityEngine.EventSystems;

public class NullCardInput : ICardInputManager
{
    public event Action<CardID> OnCardHovered;
    public event Action<CardID> OnCardHoverExited;
    public event Action<bool> OnCardInputEnabledChanged;
    public bool IsCardInputEnabled => false;
    public bool HasActiveCardInput => false; // 永遠無卡牌輸入
    public bool DimWhenDisabled => false;
    public InputData CollectInputData() => InputData.Empty;
    public void SetCardInputEnabled(bool enabled) { }
    public void OnCardPointerEnter(CardID cardId) { }
    public void OnCardPointerDown(CardID cardId, PointerEventData eventData) { }
    public void OnCardDrag(CardID cardId, PointerEventData eventData) { }
    public void OnCardPointerUp(CardID cardId, PointerEventData eventData) { }
    public void OnCardPointerExit(CardID cardId) { }
    public void ForceReset() { }
}
