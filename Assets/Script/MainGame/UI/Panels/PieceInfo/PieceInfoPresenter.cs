using ChessPieceCardProduction;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

public class PieceInfoPresenter : MonoBehaviour
{
    [Inject] private readonly ICardConfigProvider _configProvider;
    [Inject] private readonly IBoardInputService _inputService;
    [Inject] private readonly IBoardQueryService _boardQuery;
    [Inject] private readonly ITerrainRepository _terrainRepository;

    // 選填注入：確保無手牌系統的場景也能正常運作
    [InjectOptional] private readonly ICardInputManager _cardInputManager;
    [InjectOptional] private readonly IHandService _handService;
    [InjectOptional] private readonly IStandbyZone _standbyZone;

    [Header("Auto Hide Settings")]
    [SerializeField] private float _autoHideDelay = 1.2f;

    private PieceInfoView _view;
    private Coroutine _autoHideCoroutine;

    // 追蹤目前的懸停狀態，避免快速切換目標時誤觸自動收回
    private bool _isHoveringPiece;
    private bool _isHoveringCard;
    private CardID _hoveredCardId;

    #region Unity 生命週期
    void Awake()
    {
        _view = GetComponent<PieceInfoView>();
        if (_view == null)
        {
            Debug.LogWarning("PieceInfoView not found on this GameObject.");
        }
    }

    void OnEnable()
    {
        if (_view != null)
        {
            BindView();
            _view.Hide(immediate: true);
        }
    }

    void OnDisable()
    {
        CancelAutoHide();
        _isHoveringPiece = false;
        _isHoveringCard = false;
        _hoveredCardId = default;
        UnbindView();
    }
    #endregion

    #region Bind & Unbind View
    private void BindView()
    {
        UnbindView();

        _view.OnRightClickRequested += OnRightClick;

        if (_inputService != null)
        {
            _inputService.OnPieceHovered += HandlePieceHovered;
            _inputService.OnPieceHoverExited += HandlePieceHoverExited;
            _inputService.OnSelectionCanceled += HidePieceInfo;
        }

        if (_cardInputManager != null)
        {
            _cardInputManager.OnCardHovered += HandleCardHovered;
            _cardInputManager.OnCardHoverExited += HandleCardHoverExited;
        }
    }

    private void UnbindView()
    {
        if (_view != null)
        {
            _view.OnRightClickRequested -= OnRightClick;
        }

        if (_inputService != null)
        {
            _inputService.OnPieceHovered -= HandlePieceHovered;
            _inputService.OnPieceHoverExited -= HandlePieceHoverExited;
            _inputService.OnSelectionCanceled -= HidePieceInfo;
        }

        if (_cardInputManager != null)
        {
            _cardInputManager.OnCardHovered -= HandleCardHovered;
            _cardInputManager.OnCardHoverExited -= HandleCardHoverExited;
        }
    }
    #endregion

    #region Hover 事件處理
    private void HandlePieceHovered(PieceID pieceId)
    {
        if (pieceId == null) return;

        _isHoveringPiece = true;
        CancelAutoHide();
        ShowPieceInfo(pieceId);
    }

    private void HandlePieceHoverExited()
    {
        _isHoveringPiece = false;
        TryScheduleAutoHide();
    }

    private void HandleCardHovered(CardID cardId)
    {
        _isHoveringCard = true;
        _hoveredCardId = cardId;
        CancelAutoHide();
        ShowCardInfo(cardId);
    }

    private void HandleCardHoverExited(CardID cardId)
    {
        // 防競態：若滑鼠已快速切到另一張卡，忽略舊卡的 Exit 事件
        if (!Equals(_hoveredCardId, cardId)) return;

        _isHoveringCard = false;
        _hoveredCardId = default;
        TryScheduleAutoHide();
    }
    #endregion

    #region 業務邏輯 - 顯示棋子與卡牌資訊
    public void ShowPieceInfo(ChessPiece piece)
    {
        if (piece == null)
        {
            HidePieceInfo();
            return;
        }

        if (!_configProvider.TryGetConfig(piece.Type, out var config))
            return;

        string pieceName = GetLocalizedName(piece.Type);
        string position = null;
        string terrainStr = null;

        if (piece.State == PieceState.InStandby)
        {
            position = "待命區";
        }
        else if (piece.CurrentPosition != null)
        {
            position = $"({piece.CurrentPosition.X}, {piece.CurrentPosition.Y})";
            TerrainType terrainType = _terrainRepository.GetTerrainAt(piece.CurrentPosition);
            terrainStr = GetLocalizedTerrain(terrainType);
        }

        // 不再顯示會造成混淆的「已移動 / 初始位置」，改為陣營資訊（若不想顯示該行，傳 null 即可隱藏）
        string subInfo = GetPieceTeamDescription(piece);

        _view.UpdatePieceInfo(pieceName, config.defaultIcon, position, terrainStr, subInfo);

        var statusDataList = piece.ActiveStatuses.Select(s => new EventStatusUIData
        {
            Icon = s.Icon,
            Name = s.Name,
            Description = s.Description,
            RemainingTurns = s.RemainingTurns
        }).ToList();

        _view.UpdateStatuses(statusDataList);
        _view.Show();
    }

    public void ShowPieceInfo(PieceID pieceId)
    {
        var piece = _boardQuery.GetPieceById(pieceId) ?? _standbyZone?.GetPieceById(pieceId);
        ShowPieceInfo(piece);
    }

    public void ShowCardInfo(CardID cardId)
    {
        if (_handService == null) return;

        var handCard = _handService.GetHandCards().FirstOrDefault(c => Equals(c.CardId, cardId));
        if (handCard == null) return;

        if (!_configProvider.TryGetConfig(handCard.CardType, out var config))
            return;

        string cardName = GetLocalizedName(handCard.CardType);
        string cardStatus = handCard.GetStatus() == CardStatus.broken ? "狀態：破損" : "狀態：完好";

        // 卡牌不在棋盤格上，position 與 terrain 傳 null 讓 View 自動隱藏這兩列
        _view.UpdatePieceInfo(cardName, config.defaultIcon, position: null, terrain: null, subInfo: cardStatus);
        _view.UpdateStatuses(null);
        _view.Show();
    }

    private void HidePieceInfo()
    {
        CancelAutoHide();
        _view.Hide();
    }
    #endregion

    #region 自動收回計時
    private void TryScheduleAutoHide()
    {
        // 只要滑鼠還在任一棋子或卡牌上，就不啟動倒數
        if (_isHoveringPiece || _isHoveringCard) return;

        CancelAutoHide();
        if (isActiveAndEnabled)
        {
            _autoHideCoroutine = StartCoroutine(AutoHideRoutine());
        }
    }

    private void CancelAutoHide()
    {
        if (_autoHideCoroutine != null)
        {
            StopCoroutine(_autoHideCoroutine);
            _autoHideCoroutine = null;
        }
    }

    private IEnumerator AutoHideRoutine()
    {
        yield return new WaitForSecondsRealtime(_autoHideDelay);
        _autoHideCoroutine = null;

        if (!_isHoveringPiece && !_isHoveringCard)
        {
            _view.Hide();
        }
    }
    #endregion

    #region 私有方法 & 輔助方法
    private void OnRightClick()
    {
        HidePieceInfo();
    }

    private string GetPieceTeamDescription(ChessPiece piece)
    {
        if (piece.IsCaptured) return "狀態：已被俘虜";
        return piece.Team == Team.White ? "陣營：我方" : "陣營：敵方";
    }

    private string GetLocalizedName(ChessPieceType type)
    {
        return type switch
        {
            ChessPieceType.Pawn => "步兵",
            ChessPieceType.Rook => "戰車",
            ChessPieceType.Knight => "騎士",
            ChessPieceType.Bishop => "祭司",
            ChessPieceType.Queen => "女神",
            ChessPieceType.King => "主帥",
            _ => type.ToString()
        };
    }

    private string GetLocalizedTerrain(TerrainType type)
    {
        return type switch
        {
            TerrainType.Plain => "平原",
            TerrainType.Water => "水域",
            TerrainType.Mountain => "山岳",
            TerrainType.Forest => "森林",
            _ => type.ToString()
        };
    }
    #endregion
}