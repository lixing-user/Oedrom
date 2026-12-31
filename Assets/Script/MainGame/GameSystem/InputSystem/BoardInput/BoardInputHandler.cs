using System;
using UnityEngine;
using Zenject;

public enum InputState
{
    Idle,
    Pick,
    Dragging,
    PieceSelected,
}

// Interface層：接收玩家輸入（第一步）
public class BoardInputHandler : IBoardInputHandler, ITickable
{
    private readonly ITutorialOverrideService _tutorialOverride;
    private const string TutorialLockKey = "BoardInput";
    private bool _flowEnabled = true;        // 只給 facade 寫
    private bool _tutorialLockApplied;



    private readonly IBoardInputService _service;
    private readonly ICoordinateConverter _coordinateConverter;

    private readonly LayerMask _raycastLayers;
    private readonly Camera _camera;

    private bool IsTutorialLocked =>
    _tutorialOverride != null && _tutorialOverride.IsFeatureLocked(TutorialLockKey);

    public bool HasActiveBoardInput => _service.HasActivePieceOperation();

    public bool IsBoardInputEnabled => _flowEnabled && !IsTutorialLocked;

    public void SetBoardInputEnabled(bool enabled)
    {
        if (_flowEnabled == enabled) return;
        _flowEnabled = enabled;
        if (!enabled) _service.ClearHover();
    }


    public BoardInputHandler(
        IBoardInputService service,
        ICoordinateConverter converter,
         [InjectOptional] ITutorialOverrideService tutorialOverride)
    {
        _service = service;
        _coordinateConverter = converter;
        _tutorialOverride = tutorialOverride;
        _raycastLayers = LayerMask.GetMask("Tiles", "Hover", "Highlight", "Standby", "Pieces");
        _camera = Camera.main;
    }



    public void ForceReset()
    {
        // 如果有緩存的 InputData 可以在此重置
        _service.ForceCancel();
    }

    public void Tick()
    {
        bool locked = IsTutorialLocked;
        if (locked != _tutorialLockApplied)
        {
            _tutorialLockApplied = locked;
            if (locked) _service.ForceCancelAll();   // 只在教學鎖上鎖的瞬間清除，含檢視
        }

        if (!IsBoardInputEnabled) return;

        InputData inputData = CollectInputData();
        _service.ProcessInput(inputData);
    }

    public InputData CollectInputData()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, Mathf.Infinity, _raycastLayers);

        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");
        bool hasMoved = Mathf.Abs(mouseX) > 0.1f || Mathf.Abs(mouseY) > 0.1f;
        bool isDragging = Input.GetMouseButton(0) && hasMoved;

        PieceView hitPieceView = null;
        RaycastHit? pieceHit = null;

        foreach (var hit in hits)
        {
            var piece = hit.collider.GetComponent<PieceView>();
            if (piece != null)
            {
                hitPieceView = piece;
                pieceHit = hit;
                break;  // 找到第一個 piece 就停止
            }
        }

        RaycastHit finalHit = pieceHit ?? (hits.Length > 0 ? hits[0] : default);
        bool hasHit = hits.Length > 0;

        int hitLayerId = hasHit ? finalHit.collider.gameObject.layer : -1;
        string hitLayerName = hitLayerId >= 0 ? LayerMask.LayerToName(hitLayerId) : "";
        bool isHitOnBoard = hitLayerName != "Standby";

        return new InputData
        {
            Source = InputSource.Board3D,
            IsMouseDown = Input.GetMouseButtonDown(0),
            IsMouseUp = Input.GetMouseButtonUp(0),
            IsRightMouseDown = Input.GetMouseButtonDown(1),
            IsDragging = isDragging,
            Hit =  finalHit,
            HasHit = hasHit,
            MouseWorldPosition = hasHit ? finalHit.point : Vector3.zero,
            HitPiece = hitPieceView?.GetModelId(),           // PieceID
            HitTilePosition = (hasHit && isHitOnBoard) ? _coordinateConverter.WorldToGridIndex(finalHit.point) : null,
            HitLayer = hitLayerId,

            IsSpacePressed = Input.GetKeyDown(KeyCode.Space),
            IsEscapePressed = Input.GetKeyDown(KeyCode.Escape),
        };
    }
}

public interface IBoardInputHandler
{
    InputData CollectInputData();
    bool IsBoardInputEnabled { get; }
    bool HasActiveBoardInput { get; }
    void SetBoardInputEnabled(bool enabled);
    void ForceReset();
}