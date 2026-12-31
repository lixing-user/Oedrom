using ChessPieceCardProduction;
using System.Linq;
using UnityEngine;
using Zenject;

public enum ShopDropZone { None, Battle, Sell, Repair }


public class ShopInputService : ICardInputService
{
    [Inject] private SignalBus _signalBus;
    [Inject] private IHandService _handManager;
    [Inject] private ICardVisualizerService _visualizer;
    [Inject] private ICardConfigProvider _cardConfigProvider;

    private CardID _selectedCardId = CardID.Empty;
    private CardState _currentState = CardState.Idle;

    private float _pointerDownTime = 0f;
    private float _longPressThreshold = 0.4f;

    public CardState CurrentState => _currentState;

    private ShopDropZone _hoverZone = ShopDropZone.None;
    private readonly int _battleLayer = LayerMask.NameToLayer("BattleTriggerArea");
    private readonly int _sellLayer = LayerMask.NameToLayer("SellTriggerArea");
    private readonly int _repairLayer = LayerMask.NameToLayer("RepairTriggerArea");

    public event System.Action<CardID> OnCardPicked;


    public void ProcessInput(InputData inputData)
    {
        if (inputData.Source == InputSource.Board3D && inputData.IsMouseUp)
        {
            if (!string.IsNullOrEmpty(inputData.HitShopItemId))
            {
                Debug.Log($"[InputService] 玩家點擊了 3D 商品: {inputData.HitShopItemId}");
                _signalBus.Fire(new ShopItemClickedSignal { ItemId = inputData.HitShopItemId });
                return;
            }
        }

        switch (_currentState)
        {
            case CardState.Idle:
                HandleIdleState(inputData);
                break;

            case CardState.Hover:
                HandleHoverState(inputData);
                break;

            case CardState.Dragging:
                HandleDragState(inputData);
                break;
        }
    }

    public void ForceCancel()
    {
        if (_currentState != CardState.Idle)
        {
            Debug.Log("[ShopInputService] 強制取消當前操作，重置狀態");
            TransitionToIdle();
        }
    }

    #region 狀態處理邏輯
    private void HandleIdleState(InputData inputData)
    {
        if (inputData.IsMouseDown && inputData.HitCard != null && !inputData.HitCard.IsEmpty)
        {
            var card = _handManager.GetHandCards().FirstOrDefault(c => c.CardId == inputData.HitCard);
            if (card == null) return;

            if (card.GetStatus() == CardStatus.broken)
            {
                _visualizer.ShowBrokenCardWarning();
                return;
            }

            TransitionToHover(inputData, card);
        }
    }

    private void HandleHoverState(InputData inputData)
    {
        if (inputData.IsMouseUp) { TransitionToIdle(); return; }

        float timePressedDown = Time.time - _pointerDownTime;

        if (inputData.IsDragging)
        {
            // 如果按住的時間超過閾值，正式進入拖曳狀態
            if (timePressedDown >= _longPressThreshold)
            {
                var card = _handManager.GetHandCards().FirstOrDefault(c => c.CardId == _selectedCardId);
                if (card != null)
                {
                    TransitionToDragging(inputData, card);
                }
                else
                {
                    TransitionToIdle();
                }
            }
        }
    }

    private void HandleDragState(InputData inputData)
    {
        if (inputData.IsDragging)
        {
            _visualizer.UpdateDragPosition(inputData.MouseWorldPosition);
            UpdateHoverZone(inputData);
        }
        else if (inputData.IsMouseUp)
        {
            AttemptActionAndTransition(inputData);
        }
    }

    private void UpdateHoverZone(InputData d)
    {
        var zone = ShopDropZone.None;
        if (d.HasHit)
        {
            if (d.HitLayer == _battleLayer) zone = ShopDropZone.Battle;
            else if (d.HitLayer == _sellLayer) zone = ShopDropZone.Sell;
            else if (d.HitLayer == _repairLayer) zone = ShopDropZone.Repair;
        }
        if (zone == _hoverZone) return;
        _hoverZone = zone;
        FireDragSignal(true);
    }

    private void FireDragSignal(bool dragging) =>
        _signalBus.Fire(new ShopCardDragSignal { IsDragging = dragging, HoveredZone = _hoverZone });
    #endregion

    #region 狀態切換與結果執行
    private void AttemptActionAndTransition(InputData inputData)
    {
        if (inputData.HitLayer == LayerMask.NameToLayer("BattleTriggerArea"))
        {
            _signalBus.Fire(new RequestLootBattleSignal { CardId = _selectedCardId });
            _visualizer.PlayPlacementSuccessEffect();
            Debug.Log("成功拖曳至戰鬥區！");
        }
        else if (inputData.HitLayer == LayerMask.NameToLayer("SellTriggerArea"))
        {
            var card = _handManager.GetHandCards().FirstOrDefault(c => c.CardId == _selectedCardId);
            _signalBus.Fire(new RequestAddSellItemSignal { CardId = _selectedCardId, PieceType = card.CardType });
            _visualizer.PlayPlacementSuccessEffect();
            Debug.Log("成功拖曳至販售區！");
        }
        else if (inputData.HitLayer == LayerMask.NameToLayer("RepairTriggerArea"))
        {
            var card = _handManager.GetHandCards().FirstOrDefault(c => c.CardId == _selectedCardId);
            _signalBus.Fire(new RequestAddRepairItemSignal { CardId = _selectedCardId, PieceType = card.CardType });
            _visualizer.PlayPlacementSuccessEffect();
            Debug.Log("成功拖曳至修復區！");
        }
        else
        {
            _visualizer.PlayPlacementFailedEffect();
            Debug.Log("未放置在戰鬥區，取消拖曳");
        }

        TransitionToIdle();
    }

    private void TransitionToHover(InputData inputData, HandCard card)
    {
        _currentState = CardState.Hover;
        _pointerDownTime = inputData.Timestamp;
        _selectedCardId = card.CardId;
    }

    private void TransitionToDragging(InputData inputData, HandCard card)
    {
        _currentState = CardState.Dragging;

        // 向 Provider 拿取這張卡的 3D Prefab，並通知 Visualizer 生成
        if (_cardConfigProvider.TryGetConfig(card.CardType, out CardConfig config))
        {
            _visualizer.CreateDragInstance(
                card.CardType,
                config.previewPrefab,
                inputData.MouseWorldPosition,
                card.Team
            );
            FireDragSignal(true);
        }
        else
        {
            Debug.LogError($"[ShopInput] 找不到卡牌配置: {card.CardType}");
            TransitionToIdle();
        }
    }

    private void TransitionToIdle()
    {
        bool wasDragging = _currentState == CardState.Dragging;
        _currentState = CardState.Idle;
        _selectedCardId = CardID.Empty;
        _pointerDownTime = 0f;
        _visualizer.DestroyDragInstance();

        if (wasDragging) { _hoverZone = ShopDropZone.None; FireDragSignal(false); }
    }
    #endregion
}

#region Signals
public class RequestLootBattleSignal
{
    public CardID CardId;
}

public class RequestAddSellItemSignal
{
    public CardID CardId;
    public ChessPieceType PieceType; // 傳遞給 3D View 生成對應模型用
}

public class RequestAddRepairItemSignal
{
    public CardID CardId;
    public ChessPieceType PieceType; // 傳遞棋子類型，方便 3D View 生成對應模型
}

public class ShopItemClickedSignal
{
    public string ItemId;
}

public class ShopCardDragSignal
{
    public bool IsDragging;
    public ShopDropZone HoveredZone;
}
#endregion