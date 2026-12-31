using ChessPieceCardProduction;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public class TutorialHighlightService : MonoBehaviour 
{
    [Inject] private readonly ICoordinateConverter _coordinateConverter;
    [InjectOptional] private readonly IHandCardContainer _handCardContainer;

    private TutorialMaskView _maskView;
    [SerializeField] private TutorialDragPointerView _dragPointerView;
    private Camera _mainCamera;


    private void Start()
    {
        if(_maskView == null)
        {
            _maskView = GetComponent<TutorialMaskView>();
        }
        _mainCamera = Camera.main;

        _maskView.Hide();
        if (_dragPointerView != null) _dragPointerView.Hide();
    }

    #region Highlight Methods（靜態遮罩方法）
    // 由 Action 呼叫：高光 3D 棋盤的格子
    public void HighlightBoardTile(PiecePosition position)
    {
        Vector2 screenPos = PieceToScreenPoint(position);

        // 假設一個格子的遮罩大小是 150x150
        _maskView.FocusOnScreenPosition(screenPos, new Vector2(150, 150));
    }

    // 由 Action 呼叫：高光手牌
    public void HighlightHandCard(CardID cardId)
    {
        // 1. 透過 Container 獲取對應的 CardFacade
        CardFacade cardFacade = _handCardContainer?.GetCardFacade(cardId);

        if (cardFacade != null)
        {
            // 2. 將 MonoBehaviour 的 transform 轉型為 RectTransform
            RectTransform cardRect = cardFacade.transform as RectTransform;

            if (cardRect != null)
            {
                // 3. 傳遞給 View 進行高光跟隨
                _maskView.FocusOnUIElement(cardRect);
            }
        }
        else
        {
            Debug.LogWarning($"[TutorialHighlightService] 找不到 ID 為 {cardId} 的卡牌 UI");
        }
    }

    public void HighlightAnchoredUI(Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
    {
        _maskView.FocusOnAnchoredPosition(anchorMin, anchorMax, anchoredPos, size);
    }

    public void HighlightUIElement(RectTransform targetUI)
    {
        if (targetUI != null)
        {
            _maskView.FocusOnUIElement(targetUI);
        }
    }
    #endregion

    #region Drag Guide Methods（動態拖拽鼠標引導）
    /// <summary>引導玩家將指定手牌拖拽到棋盤格</summary>
    public void ShowCardToTileDragGuide(CardID cardId, PiecePosition targetTile)
    {
        if (_dragPointerView == null) return;

        CardFacade cardFacade = _handCardContainer?.GetCardFacade(cardId);
        if (cardFacade == null || cardFacade.transform is not RectTransform cardRect)
        {
            Debug.LogWarning($"[TutorialHighlightService] 找不到 ID 為 {cardId} 的卡牌 UI，無法顯示拖拽引導");
            return;
        }

        // 拖拽引導時隱藏靜態黑幕，避免擋住終點格子的射線與視線
        _maskView.Hide();

        _dragPointerView.PlayLoop(
            getStartScreenPos: () => UIToScreenPoint(cardRect),
            getEndScreenPos: () => PieceToScreenPoint(targetTile),
            pressHoldDuration: 0.4f // 對齊 CardInputService 的長按門檻
        );
    }

    /// <summary>引導玩家將棋盤上的棋子從起點格拖拽到終點格</summary>
    public void ShowTileToTileDragGuide(PiecePosition fromTile, PiecePosition toTile)
    {
        if (_dragPointerView == null) return;

        _maskView.Hide();

        _dragPointerView.PlayLoop(
            getStartScreenPos: () => PieceToScreenPoint(fromTile),
            getEndScreenPos: () => PieceToScreenPoint(toTile),
            pressHoldDuration: 0.2f // 對齊 BoardInputService 的 Pick/Drag 轉換節奏
        );
    }

    /// <summary>引導玩家將任意 UI 物件（例如 TutorialTargetRegistry 標靶）拖拽到棋盤格</summary>
    public void ShowUIToTileDragGuide(RectTransform startUI, PiecePosition targetTile, float pressHoldDuration = 0.3f)
    {
        if (_dragPointerView == null || startUI == null) return;

        _maskView.Hide();

        _dragPointerView.PlayLoop(
            getStartScreenPos: () => UIToScreenPoint(startUI),
            getEndScreenPos: () => PieceToScreenPoint(targetTile),
            pressHoldDuration: pressHoldDuration
        );
    }

    public void HideDragGuide()
    {
        if (_dragPointerView != null) _dragPointerView.Hide();
    }
    #endregion

    #region Helpers
    public void ClearAllHighlights()
    {
        _maskView.Hide();
        HideDragGuide();
    }

    private Vector2 PieceToScreenPoint(PiecePosition position)
    {
        if (_mainCamera == null) _mainCamera = Camera.main;
        Vector3 worldPos = _coordinateConverter.PieceToWorldPosition(position);
        return _mainCamera.WorldToScreenPoint(worldPos);
    }

    private Vector2 UIToScreenPoint(RectTransform targetRect)
    {
        if (targetRect == null) return Vector2.zero;

        Canvas rootCanvas = targetRect.GetComponentInParent<Canvas>()?.rootCanvas;

        // Screen Space - Camera 或 World Space：用該 Canvas 的渲染攝影機轉成螢幕像素座標
        if (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            Camera uiCam = rootCanvas.worldCamera != null ? rootCanvas.worldCamera : _mainCamera;
            return RectTransformUtility.WorldToScreenPoint(uiCam, targetRect.position);
        }

        // Screen Space - Overlay：position 本身就是螢幕像素座標
        return targetRect.position;
    }
    #endregion
}
