using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

public interface IBoardInputService
{
    void ProcessInput(InputData inputData);
    void ForceCancel();
    void ForceCancelAll(); // 只給教學鎖用

    InputState GetCurrentState();
    bool HasActivePieceOperation(); // 是否有棋子操作進行中

    event Action<InputState> OnStateChanged;
    event Action<PieceID> OnPieceSelected;
    event Action OnSelectionCanceled;
    event Action<PieceID> OnPieceInspected;
    event Action<PieceID> OnPieceHovered;   // 游標移到棋子上（由游標移動造成，僅 Idle 狀態）
    event Action OnPieceHoverExited;
    event Action<PieceID> OnPiecePlaced;    // 棋子被放到合法目標格（放開滑鼠 / 點擊放置）

    PieceID GetSelectedPiece();
    bool CanSelectPiece(PieceID pieceId);
    void ClearHover();
}


// Application 層：根據當前狀態機狀態處理輸入(第二步）
public class BoardInputService : IBoardInputService
{
    [Inject] private readonly IGameBoard _repository;
    [InjectOptional] private readonly IStandbyZone _standbyZone;
    [InjectOptional] private readonly IThreatQueryService _threatQuery;
    [InjectOptional] private readonly ITutorialOverrideService _tutorialOverride;

    [Inject] private readonly ICoordinateConverter _coordinateConverter;
    [Inject] private readonly IBoardVisualizer _tileVisualizer;
    [Inject] private readonly IPiecePreviewVisualizerService _pieceVisualizer;

    [Inject] private readonly IMoveHandler _moveHandler;
    [Inject] private readonly IMoveModeService _moveModeService;

    [Inject] private readonly List<IPieceSelectionExtension> _selectionExtensions;

    // --- 操作層面 ---
    public event Action<InputState> OnStateChanged;
    public event Action<PieceID> OnPieceSelected;
    public event Action OnSelectionCanceled;
    private PieceID _selectedPieceId;
    private PiecePosition _selectedPieceOrigin;

    // 紀錄當前正在處理這顆棋子的擴展
    private IPieceSelectionExtension _activeExtension;
    private PieceSelectionContext _selectionContext;

    private List<Vector2Int> _visualPositions;
    private InputState _state;
    private InputState _currentState
    {
        get => _state;
        set { if (_state == value) return; _state = value; OnStateChanged?.Invoke(value); }
    }
    private Vector2Int? _lastHoverPosition;

    // --- 資訊層面 ---
    public event Action<PieceID> OnPieceInspected;
    public event Action OnInspectionCanceled;
    private PieceID _inspectedPieceId;

    // --- 互動回饋層面（只給表現層訂閱，例如音效；不影響輸入流程） ---
    public event Action<PieceID> OnPieceHovered;
    public event Action OnPieceHoverExited;
    public event Action<PieceID> OnPiecePlaced;
    private PieceID _hoveredPieceId;
    private Vector2 _lastMouseScreenPos;

    private bool _isPickMode = true;
    private float _pickTime;
    private Vector2 _pickMousePos;
    private const float DRAG_THRESHOLD = 10f;
    private const float PICK_THRESHOLD = 0.2f;

    // --- 格子標記（選棋時算一次，格子與棋子預覽共用） ---
    private readonly Dictionary<Vector2Int, TileMarks> _marks = new();
    private bool _isCurrentPreviewDangerous;

    #region 安全棋子查詢機制
    /// <summary>
    /// 統一由本方法進行棋子模型查詢，涵蓋棋盤與待命區
    /// </summary>
    private ChessPiece FindPiece(PieceID pieceId)
    {
        if (pieceId == null) return null;

        // 1. 先嘗試從棋盤（IGameBoard）獲取
        var piece = _repository.GetPieceById(pieceId);
        if (piece != null) return piece;

        // 2. 若棋盤找不到，且待命區存在，則嘗試從待命區獲取
        if (_standbyZone != null)
        {
            return _standbyZone.GetPieceById(pieceId);
        }

        return null;
    }
    #endregion

    #region Input StateMachine
    public void ProcessInput(InputData inputData)
    {
        UpdateHoverVisualization(inputData);
        UpdateHoverPiece(inputData);
        UpdateDragState(inputData);

        switch (_currentState)
        {
            case InputState.Idle:
                HandleIdleState(inputData);
                break;

            case InputState.Pick:
                HandlePickState(inputData);
                break;

            case InputState.PieceSelected:
                HandlePieceSelectedState(inputData);
                break;

            case InputState.Dragging:
                HandleDraggingState(inputData);
                break;
        }
    }
    private void ResetInput()
    {
        CancelSelection();
        ClearInspection();
    }

    private void CancelSelection()
    {
        ClearPreviewThreatWarning();
        _marks.Clear();
        _tileVisualizer.RemoveHighlightTiles();
        _pieceVisualizer.ClearAllPreviews();

        if (_currentState != InputState.Idle)
        {
            _selectedPieceId = null;
            _currentState = InputState.Idle;
            OnSelectionCanceled?.Invoke();

            _selectedPieceOrigin = null;
            _selectionContext = default;
            _lastHoverPosition = null;
        }
    }

    private void ClearInspection()
    {
        if (_inspectedPieceId != null)
        {
            _inspectedPieceId = null;
            OnInspectionCanceled?.Invoke(); // UI 監聽這個事件來執行 _view.Hide()

            if (_currentState == InputState.Idle)
            {
                _tileVisualizer.RemoveHighlightTiles();
            }
        }
    }

    public void ForceCancel()
    {
        if (_currentState != InputState.Idle)
        {
            Debug.Log("[BoardInputService] 接收到強制中斷，清理棋盤狀態");
            ResetInput(); // 內部已經包含清除選取、消除預覽與高光
        }
    }

    public void ClearHover()
    {
        if (_hoveredPieceId != null)
        {
            _hoveredPieceId = null;
            OnPieceHoverExited?.Invoke();
        }
    }

    public void ForceCancelAll()
    {
        ResetInput(); // CancelSelection（清選取、預覽、高光）+ ClearInspection（關檢視面板）
        _tileVisualizer.RemoveHoverTile();
        _lastHoverPosition = null;
        ClearHover();
    }
    #endregion


    #region State Methods
    private void HandleIdleState(InputData inputData)
    {
        if (!inputData.IsMouseDown)
            return;

        if (!inputData.HasHit || inputData.HitPiece == null)
        {
            ResetInput();
            return;
        }

        if (_inspectedPieceId != inputData.HitPiece)
        {
            ResetInput();
        }

        // --- 第一階段：查看 (Inspect) ---
        var hitPiece = FindPiece(inputData.HitPiece);
        _inspectedPieceId = inputData.HitPiece;
        OnPieceInspected?.Invoke(inputData.HitPiece);
        bool isStandby = inputData.HitLayer == LayerMask.NameToLayer("Standby");

        // --- 第二階段：權限檢查 ---
        // 檢查陣營
        if (hitPiece.Team == Team.Black)
        {
            Debug.Log($"[Input] 點擊黑方棋子 {hitPiece.Type}，僅顯示資訊，不予選取。");

            if (!isStandby)
            {
                // 強制使用 Board Extension 來獲取敵方的移動範圍，純展示用
                var boardExtension = _selectionExtensions.OfType<BoardPieceSelectionExtension>().FirstOrDefault();
                if (boardExtension != null)
                {
                    var context = new PieceSelectionContext { Source = PieceSelectionSource.Board };
                    var enemyMoves = boardExtension.GetValidPlacementTiles(inputData.HitPiece, context);
                    _tileVisualizer.HighlightTiles(enemyMoves);
                }
            }
            return;
        }

        // 檢查鎖定
        if (hitPiece != null && hitPiece.IsLocked)
        {
            Debug.Log($"[Input] 棋子已鎖定，無法選取: {hitPiece.Type}");
            return;
        }

        Debug.Log($"[Idle] HitPiece={inputData.HitPiece?.GetHashCode()}, " +
            $"found={hitPiece != null}, " +
            $"IsLocked={hitPiece?.IsLocked}");

        // --- 第三階段：選取 (Select) ---
        var sortedExtensions = GetSortedExtensions(inputData.HitLayer);

        foreach (var extension in sortedExtensions)
        {
            if (!extension.IsEnabled)
            {
                Debug.Log($"[Input] 跳過停用的擴展: {extension.ExtensionName}");
                continue;
            }

            if (extension.CanSelectPiece(inputData.HitPiece, out var context))
            {
                // 1. 先備妥選取資料
                _selectedPieceId = inputData.HitPiece;
                _selectionContext = context;  // 記錄來源（Board/Standby）

                if (context.Source == PieceSelectionSource.Board)
                {
                    ChessPiece piece = _repository.GetPieceById(inputData.HitPiece);
                    if (piece == null)
                    {
                        Debug.LogError($"[Input] 找不到棋子: {inputData.HitPiece}");
                        _selectedPieceId = null;
                        _selectionContext = default;
                        return;
                    }

                    _selectedPieceOrigin = piece.CurrentPosition;
                    Debug.Log($"[Input] 設置原始位置: {_selectedPieceOrigin}");
                }
                else
                {
                    _selectedPieceOrigin = null;
                    Debug.Log($"[Input] 從待命區選擇，無原始位置");
                }

                _visualPositions = extension.GetValidPlacementTiles(inputData.HitPiece, context)
                    ?? new List<Vector2Int>();
                ShowSelectionMarks();

                Debug.Log($"[Input] 選擇棋子: {_selectedPieceId}, 來源: {context.Source}, 擴展: {extension.ExtensionName}");

                // 2. 資料齊全後才切換狀態（觸發 OnStateChanged），最後廣播選取事件
                _currentState = InputState.Pick;
                OnPieceSelected?.Invoke(_selectedPieceId);
                return;
            }
        }
        Debug.LogWarning($"[Input] 沒有啟用的擴展可以處理棋子: {inputData.HitPiece}");
    }


    private void HandlePickState(InputData inputData)
    {
        if (inputData.IsRightMouseDown)
        {
            Debug.Log("[Pick] 右鍵取消選擇");
            ResetInput();
            return;
        }

        if (!_isPickMode)
        {
            _currentState = InputState.Dragging;
            Debug.Log("[Picking → Dragging] 觸發拖拽閾值，進入 Drag 模式");
            return;
        }

        if (inputData.IsMouseUp)
        {
            if (inputData.HitPiece != null && !inputData.HitPiece.Equals(_selectedPieceId))
            {
                ChessPiece newPiece = _repository.GetPieceById(inputData.HitPiece);
                ChessPiece currentPiece = _repository.GetPieceById(_selectedPieceId);

                // 同隊棋子：切換選擇
                if (newPiece != null && currentPiece != null &&
                    newPiece.Team == currentPiece.Team)
                {
                    Debug.Log($"[Pick] 切換選擇到新棋子：{newPiece.Id}");
                    ResetInput();
                    ProcessInput(inputData);  // 重新選擇新棋子
                    return;
                }
            }

            // 前面已經排除了 !_isPickMode 的情況
            _currentState = InputState.PieceSelected;
            Debug.Log("[Picking → PieceSelected] Pick 模式");
        }
    }


    private void HandlePieceSelectedState(InputData inputData)
    {
        // 情況 A：開始拖曳（按住滑鼠移動）
        if (inputData.IsDragging)
        {
            _currentState = InputState.Dragging;
            ClearPreviewThreatWarning();
            Debug.Log("[Selected → Dragging]");
            return;
        }

        // 情況 B：點擊放置（快速點擊）
        if (inputData.IsMouseDown)
        {
            // 如果點擊了另一個棋子，且是同隊伍的，則直接切換選取
            if (inputData.HasHit && inputData.HitPiece != null && !inputData.HitPiece.Equals(_selectedPieceId))
            {
                ChessPiece newPiece = _repository.GetPieceById(inputData.HitPiece);
                ChessPiece currentPiece = _repository.GetPieceById(_selectedPieceId);

                if (newPiece != null && currentPiece != null && newPiece.Team == currentPiece.Team)
                {
                    Debug.Log($"[Selected] 切換選擇到新棋子：{newPiece.Id}");
                    ResetInput();            // 先關閉舊的
                    ProcessInput(inputData); // 遞迴處理新的點擊（會重新開啟面板）
                    return;
                }
            }

            PlaceChessPiece(inputData);
            return;
        }

        // 情況 C：右鍵取消
        if (inputData.IsRightMouseDown)
        {
            ResetInput();
        }

        if (inputData.HasHit && inputData.HitTilePosition != null && _selectedPieceId != null)
        {
            Vector2Int hoverVec = new Vector2Int(inputData.HitTilePosition.X, inputData.HitTilePosition.Y);

            // 只有游標在「合法移動範圍」內才顯示預覽
            if (_visualPositions != null && _visualPositions.Contains(hoverVec))
            {
                PiecePosition targetPos = ConvertToPosition(inputData.HitTilePosition);
                PiecePosition fromPos = _selectedPieceOrigin ?? targetPos;

                _pieceVisualizer.ShowSnappedPreview(_selectedPieceId, fromPos, targetPos);
                _pieceVisualizer.ShowMovePath(_selectedPieceOrigin, targetPos);
                UpdatePreviewThreatWarning(hoverVec);
            }
            else
            {
                // 移出合法範圍時隱藏吸附預覽
                _pieceVisualizer.ClearSnappedPreview();
                _pieceVisualizer.ClearMovePath();
                ClearPreviewThreatWarning();
            }
        }
        else
        {
            // 移出合法範圍時隱藏吸附預覽
            _pieceVisualizer.ClearSnappedPreview();
            _pieceVisualizer.ClearMovePath();
            ClearPreviewThreatWarning();
        }
    }

    private void HandleDraggingState(InputData inputData)
    {
        // 持續更新拖曳視覺
        if (inputData.IsDragging)
        {
            if (_selectedPieceId != null)
            {
                _pieceVisualizer.ShowFreeDragPreview(_selectedPieceId, inputData.MouseWorldPosition);
                UpdateDraggingMovePath(inputData);
                UpdateDraggingThreatWarning(inputData);
            }
            return;
        }

        // 放開滑鼠 → 嘗試放置
        if (inputData.IsMouseUp)
        {
            PlaceChessPiece(inputData);
        }
    }


    private void PlaceChessPiece(InputData inputData)
    {
        if (!inputData.HasHit || inputData.HitTilePosition == null)
        {
            Debug.LogWarning("未點擊到有效格子");
            ResetInput();
            return;
        }

        PiecePosition targetPos = ConvertToPosition(inputData.HitTilePosition);

        switch (_selectionContext.Source)
        {
            case PieceSelectionSource.Board:
                PlaceFromBoard(targetPos);
                break;

            case PieceSelectionSource.Standby:
                PlaceFromStandby(targetPos);
                break;
        }
    }

    private void PlaceFromBoard(PiecePosition targetPos)
    {
        var strategy = _moveModeService.GetCurrentStrategy();
        if (strategy == null)
        {
            Debug.LogError($"當前模式 {_moveModeService.CurrentMode} 無可用策略");
            ResetInput();
            return;
        }
        if (_tutorialOverride != null &&
    _tutorialOverride.IsMoveRestricted(new Vector2Int(targetPos.X, targetPos.Y)))
        {
            Debug.Log($"[Input] 教學限制:不允許移動到 {targetPos}");
            ResetInput();   // 清掉拖曳預覽、棋子回原位;持久高光不受影響
            return;
        }

        PieceID movingPiece = _selectedPieceId;
        PiecePosition originPos = _selectedPieceOrigin;
        bool isLegalTarget = IsLegalTarget(targetPos);   // ResetInput 之後 _visualPositions 仍在，但先判斷較直觀

        ResetInput();

        strategy.ExecuteMove(movingPiece, originPos, targetPos);

        // 放在實際移動之後：音效訂閱者出錯也不會影響移動本身。不合法的目標格不算「放置」。
        if (isLegalTarget) OnPiecePlaced?.Invoke(movingPiece);
    }

    private void PlaceFromStandby(PiecePosition targetPos)
    {
        if (!_visualPositions.Any(p => p.x == targetPos.X && p.y == targetPos.Y))
        {
            Debug.LogWarning($"[Input] 目標位置 {targetPos} 對於待命區棋子是無效的");
            ResetInput();
            return;
        }

        PieceID movingPiece = _selectedPieceId;

        ResetInput();

        bool success = _moveHandler.RestoreFromStandby(movingPiece, targetPos);

        if (success)
        {
            Debug.Log($"[Input] 從待命區放置成功: {movingPiece} → {targetPos}");
            OnPiecePlaced?.Invoke(movingPiece);
        }
        else
        {
            Debug.LogError($"[Input] 從待命區放置失敗");
        }
    }
    #endregion


    #region Helper Methods
    private PiecePosition ConvertToPosition(TilePosition tilePos)
    {
        return _coordinateConverter.GridIndexToPiecePosition(tilePos);
    }

    private void UpdateHoverVisualization(InputData inputData)
    {
        if (inputData.HitTilePosition == null)
        {
            if (_lastHoverPosition.HasValue)
            {
                _tileVisualizer.RemoveHoverTile();
                _lastHoverPosition = null;
            }
            return;
        }

        Vector2Int currentPosition = new Vector2Int(
            inputData.HitTilePosition.X,
            inputData.HitTilePosition.Y
        );

        // 只在位置改變時才更新
        if (_lastHoverPosition.HasValue && _lastHoverPosition.Value == currentPosition)
        {
            return;  // 位置沒變，跳過更新
        }

        _tileVisualizer.UpdateHoverTiles(currentPosition);
        _lastHoverPosition = currentPosition;
    }

    /// <summary>
    /// 偵測「游標移到棋子上」。只有同時滿足下列條件才發 OnPieceHovered：
    /// 1. 游標下的棋子改變了；2. 這一幀滑鼠有移動（棋子在靜止游標下生成或移動不算）；3. 目前沒有進行中的操作。
    /// 追蹤用的 _hoveredPieceId 在任何狀態下都會更新，所以操作結束回到 Idle 時不會誤觸發。
    /// </summary>
    private void UpdateHoverPiece(InputData inputData)
    {
        PieceID hit = inputData.HasHit ? inputData.HitPiece : null;

        Vector2 mousePos = Input.mousePosition;
        bool mouseMoved = mousePos != _lastMouseScreenPos;
        _lastMouseScreenPos = mousePos;

        if (Equals(hit, _hoveredPieceId)) return;

        PieceID prev = _hoveredPieceId;
        _hoveredPieceId = hit;

        if (hit != null)
        {
            if (mouseMoved && _currentState == InputState.Idle)
                OnPieceHovered?.Invoke(hit);
        }
        else if (prev != null)
        {
            OnPieceHoverExited?.Invoke();
        }
    }

    /// <summary>目標格是否在目前選取棋子的合法移動範圍內（與待命區放置的檢查方式相同）。</summary>
    private bool IsLegalTarget(PiecePosition targetPos)
    {
        return _visualPositions != null &&
               _visualPositions.Any(p => p.x == targetPos.X && p.y == targetPos.Y);
    }

    private void UpdateDragState(InputData inputData)
    {
        if (inputData.IsMouseDown)
        {
            _pickTime = Time.time;
            _pickMousePos = Input.mousePosition;
            _isPickMode = true;
        }
        else if (_currentState == InputState.Pick)
        {
            float deltaTime = Time.time - _pickTime;
            float deltaDist = Vector2.Distance(Input.mousePosition, _pickMousePos);

            if (deltaDist > DRAG_THRESHOLD || deltaTime > PICK_THRESHOLD)
            {
                _isPickMode = false;  // 進入 drag 模式
            }
        }
    }

    private void UpdateDraggingThreatWarning(InputData inputData)
    {
        if (inputData.HasHit && inputData.HitTilePosition != null && _visualPositions != null)
        {
            Vector2Int hoverVec = new Vector2Int(inputData.HitTilePosition.X, inputData.HitTilePosition.Y);
            if (_visualPositions.Contains(hoverVec))
            {
                UpdatePreviewThreatWarning(hoverVec);
                return;
            }
        }

        ClearPreviewThreatWarning();
    }

    private void UpdateDraggingMovePath(InputData inputData)
    {
        if (_selectedPieceOrigin != null &&
            inputData.HasHit &&
            inputData.HitTilePosition != null &&
            _visualPositions != null)
        {
            Vector2Int hoverVec = new Vector2Int(inputData.HitTilePosition.X, inputData.HitTilePosition.Y);
            if (_visualPositions.Contains(hoverVec))
            {
                PiecePosition targetPos = ConvertToPosition(inputData.HitTilePosition);
                _pieceVisualizer.ShowMovePath(_selectedPieceOrigin, targetPos);
                return;
            }
        }

        _pieceVisualizer.ClearMovePath();
    }

    private bool ShouldCheckThreat()
    {
        if (_threatQuery == null || _selectedPieceId == null)
            return false;

        // 佈陣與友軍換位模式下不觸發敵方威脅提示
        if (_selectionContext.Source == PieceSelectionSource.Board)
        {
            var strategy = _moveModeService?.GetCurrentStrategy();
            if (strategy is SetupMoveStrategy || strategy is SwapMoveStrategy)
                return false;
        }

        return true;
    }

    private void ShowSelectionMarks()
    {
        _marks.Clear();

        ChessPiece mover = FindPiece(_selectedPieceId);
        bool checkDanger = ShouldCheckThreat();

        foreach (var tile in _visualPositions)
        {
            var position = new PiecePosition(tile.x, tile.y);
            ChessPiece target = _repository.GetPieceAt(position);
            TileMarks marks = TileMarks.Move;

            if (mover != null && target != null && !target.IsCaptured && target.Team != mover.Team)
                marks |= TileMarks.Attack;

            if (checkDanger && _threatQuery.IsPositionThreatenedAfterMove(_selectedPieceId, position))
                marks |= TileMarks.Danger;

            _marks[tile] = marks;
        }

        _tileVisualizer.ShowMarks(_marks);
    }

    private void UpdatePreviewThreatWarning(Vector2Int tileVec)
    {
        bool isDangerous = _marks.TryGetValue(tileVec, out TileMarks marks) &&
                           (marks & TileMarks.Danger) != 0;

        if (isDangerous == _isCurrentPreviewDangerous)
            return;

        _isCurrentPreviewDangerous = isDangerous;
        _pieceVisualizer.SetDangerWarning(isDangerous);
    }

    private void ClearPreviewThreatWarning()
    {
        if (_isCurrentPreviewDangerous)
        {
            _isCurrentPreviewDangerous = false;
            _pieceVisualizer.SetDangerWarning(false);
        }
    }
    #endregion

    #region 查詢方法
    public InputState GetCurrentState() => _currentState;

    public bool HasActivePieceOperation()
    {
        return _currentState != InputState.Idle;
    }

    public PieceID GetSelectedPiece()
    {
        return _selectedPieceId;
    }

    private List<IPieceSelectionExtension> GetSortedExtensions(int hitLayer)
    {
        string layerName = LayerMask.LayerToName(hitLayer);

        // 根據 Layer 決定優先順序
        if (layerName == "Standby")
        {
            // 待命區 Layer：StandbyExtension 優先
            return _selectionExtensions
                .OrderByDescending(e => e.ExtensionName == "StandbyPieceSelection")
                .ToList();
        }
        else if (layerName == "Pieces")
        {
            // 棋子 Layer：BoardExtension 優先
            return _selectionExtensions
                .OrderByDescending(e => e.ExtensionName == "BoardPieceSelection")
                .ToList();
        }

        return _selectionExtensions;
    }

    /// <summary>
    /// 查詢指定棋子目前是否可被玩家操作（與 HandleIdleState 的選取權限規則一致）。
    /// </summary>
    public bool CanSelectPiece(PieceID pieceId)
    {
        if (_currentState != InputState.Idle || pieceId == null)
            return false;

        var piece = FindPiece(pieceId);
        if (piece == null || piece.Team == Team.Black || piece.IsLocked)
            return false;

        foreach (var extension in _selectionExtensions)
        {
            if (extension.IsEnabled && extension.CanSelectPiece(pieceId, out _))
                return true;
        }

        return false;
    }
    #endregion
}