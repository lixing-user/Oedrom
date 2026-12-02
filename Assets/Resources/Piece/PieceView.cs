using ChessPieceCardProduction;
using DG.Tweening;
using UnityEngine;
using Zenject;

//[RequireComponent(typeof(PieceFacing))]
public class PieceView : MonoBehaviour
{
    #region 屬性
    [SerializeField] private PieceFacing _facing;
    [SerializeField] private bool _currentReversed;   // 僅供 Inspector 除錯

    [Header("棋子基本信息")]
    [SerializeField] private string _pieceIdValue;
    [SerializeField] private string _sourceCardIdValue;

    [Header("棋盤位置")]
    [SerializeField] private int _currentX;
    [SerializeField] private int _currentY;
    [SerializeField] private Team _currentTeam;

    [Header("Target Flag")]
    [SerializeField] private Collider _heightReferenceCollider; // 留空則自動抓子物件的 Collider
    [SerializeField] private float _flagMargin = 0.3f;          // 旗幟離碰撞盒頂端的距離（棋子本地單位）

    [Inject] private ChessPiece _model;
    [Inject] private BoardSettings _settings;
    [Inject(Id = "InitialPosition")] private Vector3 _initialPos;

    protected MeshRenderer[] _renderers;
    protected MaterialPropertyBlock _block;
    private Material _teamMaterial;
    private bool _isTemporaryMaterial; // 是否使用暫時材質（例如待命區），不覆蓋隊伍材質

    private Vector3 _baseScale;
    #endregion

    #region 初始化
    private void Awake()
    {
        if (_facing == null) _facing = GetComponent<PieceFacing>();
        InitializeRenderer();

        _baseScale = transform.localScale;   // 保留 prefab 原始尺寸
        ApplySize();

        if (_model != null)
        {
            _pieceIdValue = _model.Id.ToString();

            _sourceCardIdValue = _model.SourceCardId != null
             ? _model.SourceCardId.ToString()
             : "None (非卡牌來源)";

            var pos = _model.CurrentPosition;
            if (pos != null)
            {
                _currentX = pos.X;
                _currentY = pos.Y;
                _currentTeam = _model.Team;
            }

            _currentReversed = _model.IsReversed;
            RefreshFacing();   // 讀檔、開局擺放：由 Model 決定底座方向
        }
    }

    private void InitializeRenderer()
    {
        if (_renderers == null)
        {
            _renderers = GetComponentsInChildren<MeshRenderer>(true);
            _block = new MaterialPropertyBlock();

            if (_renderers == null || _renderers.Length == 0)
            {
                Debug.LogWarning($"[PieceView] {_pieceIdValue} 找不到 MeshRenderer，材質變色將失效！");
            }
        }
    }
    #endregion

    #region 公開方法（供 Spawner 調用）
    public void SetPosition(Vector3 worldPos)
    {
        UpdateWorldPosition(worldPos);
    }

    public Vector3 GetTargetScale()
    {
        float size = _settings != null ? _settings.PieceVisualSize : 1f;
        return _baseScale * size;
    }

    public void ApplySize() => transform.localScale = GetTargetScale();

    public void SetMaterial(Material material)
    {
        _teamMaterial = material;
        _isTemporaryMaterial = false;
        ApplyMaterial(material);
    }

    /// 暫時換成其他材質（例如待命區），不覆蓋隊伍材質
    public void SetTemporaryMaterial(Material material) 
    {
        _isTemporaryMaterial = true; 
        ApplyMaterial(material);
    }

    /// 還原成隊伍材質（從待命區回到棋盤時呼叫）
    public void RestoreTeamMaterial() 
    { 
        _isTemporaryMaterial = false; 
        ApplyMaterial(_teamMaterial); 
    }

    private void ApplyMaterial(Material material)
    {
        if (material == null) return;
        InitializeRenderer();

        foreach (var r in _renderers)
        {
            // 取得整個材質陣列，每個槽位都換掉
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = material;
            r.sharedMaterials = mats;

            // 清掉舊的 PropertyBlock，避免覆蓋新材質的屬性
            r.SetPropertyBlock(null);
        }
    }

    public void UpdateTeamVisual(Team newTeam)
    {
        if (_renderers == null) return;

        // 1. 改變材質顏色 (這裡假設你用 MaterialPropertyBlock 控制顏色)
        if (_block == null) _block = new MaterialPropertyBlock();

        var mat = GetTeamMaterial(newTeam);
        if (mat != null)
        {
            _teamMaterial = mat;                              // 更新隊伍材質
            if (!_isTemporaryMaterial) ApplyMaterial(mat);    // 待命期間不蓋掉暫時材質
        }
        RefreshFacing(newTeam);
    }

    private Material GetTeamMaterial(Team team)
    {
        var mats = _settings != null ? _settings.TeamMaterials : null;
        int i = (int)team;
        return (mats != null && i >= 0 && i < mats.Length) ? mats[i] : null;
    }

    public void SetLayer(string layerName)
    {
        transform.gameObject.layer = LayerMask.NameToLayer(layerName);
    }

    public void SyncLogicalPosition()
    {
        if (_model != null)
        {
            if (_model.CurrentPosition != null)
            {
                _currentX = _model.CurrentPosition.X;
                _currentY = _model.CurrentPosition.Y;
                _currentTeam = _model.Team;
                _currentReversed = _model.IsReversed;
            }
            else
            {
                // 標記為 -1，代表目前不在棋盤上（例如在待命區或已陣亡）
                _currentX = -1;
                _currentY = -1;
                _currentTeam = _model.Team;
                _currentReversed = _model.IsReversed;
            }
        }
    }


    /// <summary>旗幟最低點，位於 PieceView 根節點的「本地 Y」</summary>
    public float GetFlagLocalHeight(float fallback = 1.5f)
    {
        var col = _heightReferenceCollider != null
            ? _heightReferenceCollider
            : GetComponentInChildren<Collider>();

        // 沒有 collider，或出生動畫 scale 剛好為 0 時，避免除以零
        if (col == null || Mathf.Abs(transform.lossyScale.y) < 0.0001f)
            return fallback + _flagMargin;

        Vector3 topWorld = col is BoxCollider box
            ? box.transform.TransformPoint(box.center + Vector3.up * (box.size.y * 0.5f))
            : new Vector3(col.bounds.center.x, col.bounds.max.y, col.bounds.center.z);

        // 轉回根節點本地座標，Pool 直接當 localPosition.y 用，縮放會自動抵銷
        return transform.InverseTransformPoint(topWorld).y + _flagMargin;
    }


    // ---- 朝向 API ----
    /// 底座與本體一起回到「前進方向」（由 Team + IsReversed 決定）
    public void RefreshFacing(Team? teamOverride = null, float duration = 0f)
    {
        Team team = teamOverride ?? GetTeam();
        float yaw = team == Team.White ? 0f : 180f;
        if (IsReversed()) yaw = (yaw + 180f) % 360f;
        _facing.SetAdvanceYaw(yaw, duration);
    }

    /// 只轉本體
    public void FaceTowards(Vector3 worldPos) => _facing.FaceTowards(worldPos);
    #endregion

    #region 動畫邏輯
    private void UpdateWorldPosition(Vector3 worldPos)
    {
        transform.DOKill();
        ApplySize();

        // 更新位置
        transform.position = worldPos;

        var boardPos = _model.CurrentPosition;
        if (boardPos != null)
        {
            _currentX = boardPos.X;
            _currentY = boardPos.Y;
        }

        Debug.Log($"[PieceView] {_model.Id} 位置已更新到 {worldPos}, 棋盤座標 ({_currentX}, {_currentY})");
    }

    // 一般移動
    public Tween DOMoveTo(Vector3 targetWorldPos, float duration)
    {
        _facing.DOFaceTowards(targetWorldPos, 0.2f);   // 只轉本體
        return transform.DOMove(targetWorldPos, duration).SetEase(Ease.InOutSine);
    }

    // 動態拋物線移動（依地形高度、距離與著地力道演出）
    public Tween DOMoveArcTo(
        Vector3 targetWorldPos,
        float apexY,
        float duration,
        float riseRatio = 0.65f)
    {
        transform.DOKill();
        ApplySize();

        _facing.DOFaceTowards(targetWorldPos, Mathf.Min(0.2f, duration * 0.35f));

        float clampedRatio = Mathf.Clamp(riseRatio, 0.5f, 0.85f);
        float riseDuration = duration * 0.45f;
        float fallDuration = duration * 0.55f;

        // 垂直拋物線：上升減速、下落快速加速砸地
        Sequence ySeq = DOTween.Sequence();
        ySeq.Append(transform.DOMoveY(apexY, riseDuration).SetEase(Ease.OutQuad));
        ySeq.Append(transform.DOMoveY(targetWorldPos.y, fallDuration).SetEase(Ease.InCubic));

        // 組合水平位移與垂直拋物線
        Sequence moveSeq = DOTween.Sequence().SetLink(gameObject);
        moveSeq.Join(transform.DOMoveX(targetWorldPos.x, duration).SetEase(Ease.InOutSine));
        moveSeq.Join(transform.DOMoveZ(targetWorldPos.z, duration).SetEase(Ease.InOutSine));
        moveSeq.Join(ySeq);

        return moveSeq;
    }

    // 戰鬥跳躍
    public Tween DOJumpTo(Vector3 targetWorldPos, float jumpPower, int numJumps, float duration)
    {
        _facing.DOFaceTowards(targetWorldPos, 0.1f);
        return transform.DOJump(targetWorldPos, jumpPower, numJumps, duration);
    }

    // 陣亡縮放消失
    public Tween DODie()
    {
        return transform.DOScale(Vector3.zero, 0.5f)
                        .SetEase(Ease.InBack)
                        .OnComplete(() => Destroy(gameObject));
    }
    #endregion

    #region Domain 查詢（供其他系統使用）
    /// <summary>
    /// 獲取 Domain Model 的 ID（用於 Repository 查詢）
    /// </summary>
    public PieceID GetModelId() => _model?.Id;
    public CardID GetSourceCardId() => _model?.SourceCardId;
    public bool IsFromCard() => _model?.SourceCardId != null;

    public ChessPieceType GetPieceType() => _model?.Type ?? ChessPieceType.None;
    public Team GetTeam() => _model?.Team ?? Team.White;
    public PiecePosition GetPosition() => _model?.CurrentPosition;
    public bool IsCaptured() => _model?.IsCaptured ?? false;
    public bool HasMoved() => _model?.HasMoved ?? false;
    public bool IsReversed() => _model?.IsReversed ?? false;
    #endregion

    public class Factory : PlaceholderFactory<ChessPieceType, ChessPiece, Vector3, PieceView> //Vector3  參數是「初始世界座標」
    {
    }
}
