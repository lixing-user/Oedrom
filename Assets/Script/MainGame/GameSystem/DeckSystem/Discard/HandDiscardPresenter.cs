using ChessPieceCardProduction;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

// Application/Hand/IHandOverflowDiscardHandler.cs
public interface IHandOverflowDiscardHandler
{
    // 開啟超額棄牌警告與選牌 UI，並掛起協程直到玩家完成棄牌並關閉面板。
    IEnumerator HandleOverflowAsync(int requiredDiscardCount);

    // 當 ResolutionPhase 被強制離開（OnExit）時安全關閉 UI，避免殘留。
    void ForceCancel();
}

public class HandDiscardPresenter : MonoBehaviour, IHandOverflowDiscardHandler
{
    [Inject] private IHandService _handService;
    [Inject] private IPieceIconResolver _iconResolver;

    private HandDiscardView _view;
    private readonly List<CardID> _selectedCardIds = new();

    private int _requiredDiscardCount;
    private bool _isWaitingForConfirm;

    private void Awake()
    {
        _view = GetComponent<HandDiscardView>();
    }

    private void Start()
    {
        _view.OnSlotToggled += OnSlotToggled;
        _view.OnConfirmClicked += OnConfirmClicked;
    }

    private void OnDestroy()
    {
        if (_view != null)
        {
            _view.OnSlotToggled -= OnSlotToggled;
            _view.OnConfirmClicked -= OnConfirmClicked;
        }

        ForceCancel();
    }

    #region IHandOverflowDiscardHandler
    public IEnumerator HandleOverflowAsync(int requiredDiscardCount)
    {
        var handCards = _handService.GetHandCards();
        int actualRequired = Mathf.Min(requiredDiscardCount, handCards.Count);

        if (actualRequired <= 0)
            yield break;

        _selectedCardIds.Clear();
        _requiredDiscardCount = actualRequired;
        _isWaitingForConfirm = true;

        // 全部手牌皆納入選項（自選模式不保護 King）
        var uiData = handCards.Select(card => new HandDiscardUIData
        {
            CardId = card.CardId,
            Type = card.CardType,
            DisplayName = card.CardType.ToString(),
            Icon = _iconResolver.GetIcon(card.CardType),
            IsBroken = card.GetStatus() == CardStatus.broken
        }).ToList();

        _view.SetupCardOptions(uiData);
        _view.SetWarningInfo(
            _handService.GetCurrentHandCount(),
            _handService.GetMaxHandSize(),
            _requiredDiscardCount);
        _view.UpdateSelectionState(0, _requiredDiscardCount);
        _view.ShowPanel();

        // 掛起 ResolutionPhase 協程，直到玩家確認棄牌或被 ForceCancel 中止
        while (_isWaitingForConfirm)
        {
            yield return null;
        }
    }

    public void ForceCancel()
    {
        if (!_isWaitingForConfirm) return;

        _isWaitingForConfirm = false;
        _requiredDiscardCount = 0;
        _selectedCardIds.Clear();

        if (_view != null)
        {
            _view.HidePanel();
        }
    }
    #endregion

    #region UI Callbacks
    private void OnSlotToggled(CardID cardId, bool isSelected)
    {
        if (!_isWaitingForConfirm) return;

        if (isSelected)
        {
            if (!_selectedCardIds.Contains(cardId) && _selectedCardIds.Count < _requiredDiscardCount)
            {
                _selectedCardIds.Add(cardId);
            }
        }
        else
        {
            _selectedCardIds.Remove(cardId);
        }

        _view.UpdateSelectionState(_selectedCardIds.Count, _requiredDiscardCount);
    }

    private void OnConfirmClicked()
    {
        if (!_isWaitingForConfirm) return;
        if (_selectedCardIds.Count != _requiredDiscardCount) return;

        // 批次移除玩家選取的卡牌，觸發手牌 UI 同步更新與間距重算
        var toDiscard = new List<CardID>(_selectedCardIds);
        _handService.RemoveCards(toDiscard, RemovalReason.Discarded);

        Debug.Log($"[HandDiscardPresenter] 玩家已自選棄置 {toDiscard.Count} 張超額手牌");

        _selectedCardIds.Clear();
        _requiredDiscardCount = 0;
        _view.HidePanel();

        // 解除等待，讓 ResolutionPhase 繼續進入 EndPhase
        _isWaitingForConfirm = false;
    }
    #endregion
}