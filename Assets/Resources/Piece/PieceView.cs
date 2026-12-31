using ChessPieceCardProduction;
using DG.Tweening;
using UnityEngine;
using Zenject;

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

    [Header("視覺容器（留空則自動抓第一個子物件）")]
    [SerializeField] private Transform _visualRoot;

    [Header("Hover 視覺")]
    [SerializeField] private Color _hoverEmissionColor = new Color(0.35f, 0.32f, 0.25f, 1f);

    [Inject] private ChessPiece _model;
    [Inject] private BoardSettings _settings;
    [Inject(Id = "InitialPosition")] private Vector3 _initialPos;

    protected MeshRenderer[] _renderers;
    protected MaterialPropertyBlock _block;
    private Material _teamMaterial;
    private bool _isTemporaryMaterial; // 是否使用暫時材質（例如待命區），不覆蓋隊伍材質

    private Vector3 _baseScale;
    private Vector3 _visualBaseLocalPos;
    private Quaternion _visualBaseLocalRot;
    private Sequence _impactJoltSeq;

    [Header("拿起視覺")]
    [SerializeField] private float _liftHeight = 0.75f;    // 世界單位；太高時點模型上緣可能穿過根節點 Collider
    [SerializeField] private float _liftScale = 1.1f;
    [SerializeField] private float _liftDuration = 0.15f;
    [SerializeField] private float _dropDuration = 0.12f;

    [Header("待命區召回")]
    [SerializeField] private float _returnRiseDuration = 0.3f;
    [SerializeField] private float _returnHangDuration = 0.2f;
    [SerializeField] private float _returnSlamDuration = 0.22f;

    private Transform _liftRoot;   // _visualRoot 的父層，只給拿起／放下使用
    private bool _isHeld;

    public bool IsMoving { get; private set; }

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private bool _isHovered;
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

        if (_visualRoot == null && transform.childCount > 0)
            _visualRoot = transform.GetChild(0);

        if (_visualRoot != null)
        {
            _visualBaseLocalPos = _visualRoot.localPosition;
            _visualBaseLocalRot = _visualRoot.localRotation;
        }

        CreateLiftRoot();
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

    /// 在 _visualRoot 上方插入一層，讓拿起動畫與受震歸位（ResetVisualRootPose）互不覆蓋
    private void CreateLiftRoot()
    {
        if (_visualRoot == null || _visualRoot == transform) return;

        _liftRoot = new GameObject("LiftRoot").transform;
        _liftRoot.SetParent(_visualRoot.parent, false);   // 本地座標為零、無旋轉、縮放 1
        _liftRoot.SetSiblingIndex(_visualRoot.GetSiblingIndex());
        _visualRoot.SetParent(_liftRoot, false);          // 保留原本的本地姿態
    }
    #endregion

    #region 公開方法（供 Spawner 調用）
    public void SetPosition(Vector3 worldPos)
    {
        UpdateWorldPosition(worldPos);
    }

    public void SetHovered(bool isHovered)
    {
        if (_isHovered == isHovered) return;
        _isHovered = isHovered;
        ApplyHoverVisual();
    }

    /// 玩家拿起／放下棋子。只動 _liftRoot，根節點與 Collider 留在原格
    public void SetHeld(bool isHeld)
    {
        if (_liftRoot == null || _isHeld == isHeld) return;
        _isHeld = isHeld;

        _liftRoot.DOKill();

        float parentScaleY = Mathf.Max(Mathf.Abs(_liftRoot.parent.lossyScale.y), 0.001f);
        float targetY = isHeld ? _liftHeight / parentScaleY : 0f;
        float targetScale = isHeld ? _liftScale : 1f;
        float duration = isHeld ? _liftDuration : _dropDuration;
        Ease ease = isHeld ? Ease.OutBack : Ease.InQuad;

        _liftRoot.DOLocalMoveY(targetY, duration).SetEase(ease).SetLink(gameObject);
        _liftRoot.DOScale(targetScale, duration).SetEase(ease).SetLink(gameObject);
    }

    // 開關「可行動棋子專屬光」的 Rendering Layer（不影響原本的 Default 受光與 Hover Emission）
    public void SetActivePieceLight(bool enabled, uint activeLayerBit)
    {
        InitializeRenderer();
        if (_renderers == null) return;

        foreach (var r in _renderers)
        {
            if (r == null) continue;
            uint current = r.renderingLayerMask;
            r.renderingLayerMask = enabled
                ? (current | activeLayerBit)
                : (current & ~activeLayerBit);
        }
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
        material.EnableKeyword("_EMISSION");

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
        if (_isHovered) ApplyHoverVisual();
    }

    private void ApplyHoverVisual()
    {
        InitializeRenderer();
        if (_renderers == null || _renderers.Length == 0) return;

        foreach (var r in _renderers)
        {
            if (r == null) continue;

            if (_isHovered)
            {
                r.GetPropertyBlock(_block);
                _block.SetColor(EmissionColorId, _hoverEmissionColor);
                r.SetPropertyBlock(_block);
            }
            else
            {
                // 還原材質原本屬性（若未來有其他系統共用 PropertyBlock，改為寫入 Color.black 即可）
                r.SetPropertyBlock(null);
            }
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
        KillImpactJolt();
        IsMoving = false;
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

    // 生成演出：從高空起點飛向目標格並加速重擊桌面
    public Tween DOSpawnSlamFrom(
        Vector3 startWorldPos,
        Vector3 targetWorldPos,
        float duration,
        float delay = 0f)
    {
        transform.DOKill();
        KillImpactJolt();
        IsMoving = true;

        // 1. 先將棋子移到高空起點並縮放為 0（等待 delay 期間完全隱藏）
        transform.position = startWorldPos;
        transform.localScale = Vector3.zero;
        Vector3 targetScale = GetTargetScale();

        float scaleInDuration = Mathf.Min(0.12f, duration * 0.35f);

        Sequence seq = DOTween.Sequence().SetTarget(transform).SetLink(gameObject);
        if (delay > 0f)
            seq.AppendInterval(delay);

        // 2. 起飛瞬間快速顯現，同時水平快飛到位、垂直加速砸地
        seq.Append(transform.DOScale(targetScale, scaleInDuration).SetEase(Ease.OutQuad));
        seq.Join(transform.DOMoveX(targetWorldPos.x, duration).SetEase(Ease.OutQuad));
        seq.Join(transform.DOMoveZ(targetWorldPos.z, duration).SetEase(Ease.OutQuad));
        seq.Join(transform.DOMoveY(targetWorldPos.y, duration).SetEase(Ease.InCubic));

        seq.OnComplete(() =>
        {
            transform.position = targetWorldPos;
            ApplySize();
        });
        seq.OnKill(() => IsMoving = false);

        return seq;
    }

    // 待命區召回：衝出畫面 → 在目標格上空停一拍 → 重擊落地
    public Tween DOReturnSlam(Vector3 targetWorldPos, System.Action onImpact = null)
    {
        transform.DOKill();
        KillImpactJolt();
        IsMoving = true;
        ApplySize();

        // 飛行期間不可點選
        var col = GetComponent<Collider>();
        if (col != null) col.enabled = false;

        Vector3 exitPos = GetOffscreenPoint(transform.position);
        Vector3 entryPos = GetOffscreenPoint(targetWorldPos);
        Vector3 size = GetTargetScale();
        Vector3 squash = Vector3.Scale(size, new Vector3(1.2f, 0.75f, 1.2f));

        Sequence seq = DOTween.Sequence().SetTarget(transform).SetLink(gameObject);

        // 1. 微微下沉蓄力後衝出畫面
        seq.Append(transform.DOMove(exitPos, _returnRiseDuration).SetEase(Ease.InBack, 0.6f));

        // 2. 在畫面外換到目標格上空，停一拍製造期待感
        seq.AppendCallback(() => transform.position = entryPos);
        seq.AppendInterval(_returnHangDuration);

        // 3. 加速重擊
        seq.Append(transform.DOMove(targetWorldPos, _returnSlamDuration).SetEase(Ease.InQuart));

        // 4. 觸地瞬間回饋，接壓扁回彈
        seq.AppendCallback(() => onImpact?.Invoke());
        seq.Append(transform.DOScale(squash, 0.06f).SetEase(Ease.OutQuad));
        seq.Append(transform.DOScale(size, 0.16f).SetEase(Ease.OutBack));

        seq.OnKill(() =>
        {
            IsMoving = false;
            if (col != null) col.enabled = true;
        });

        return seq;
    }

    // 沿斜上方找出剛好超出畫面頂端的點（任何俯角的鏡頭都適用）
    private static Vector3 GetOffscreenPoint(Vector3 from)
    {
        Camera cam = Camera.main;
        if (cam == null) return from + Vector3.up * 8f;

        Vector3 screenUp = Vector3.ProjectOnPlane(cam.transform.up, Vector3.up).normalized;
        Vector3 dir = (Vector3.up * 2f + screenUp).normalized;

        float distance = 3f;
        while (distance < 30f && cam.WorldToViewportPoint(from + dir * distance).y < 1.1f)
            distance += 0.5f;

        return from + dir * distance;
    }

    // 一般移動
    public Tween DOMoveTo(Vector3 targetWorldPos, float duration)
    {
        KillImpactJolt();
        IsMoving = true;
        _facing.DOFaceTowards(targetWorldPos, 0.2f);
        return transform.DOMove(targetWorldPos, duration)
            .SetEase(Ease.InOutSine)
            .OnKill(() => IsMoving = false);
    }

    // 動態拋物線移動（依地形高度、距離與著地力道演出）
    public Tween DOMoveArcTo(Vector3 targetWorldPos, MoveAnimParams anim)
    {
        transform.DOKill();
        KillImpactJolt();
        IsMoving = true;
        ApplySize();

        _facing.DOFaceTowards(targetWorldPos, Mathf.Min(0.2f, anim.RiseDuration * 0.5f));

        Sequence moveSeq = DOTween.Sequence().SetTarget(transform).SetLink(gameObject);

        if (anim.IsCaptureSlam)
        {
            // 1. 躍起並減速停在目標格正上方
            moveSeq.Append(transform.DOMoveX(targetWorldPos.x, anim.RiseDuration).SetEase(Ease.OutCubic));
            moveSeq.Join(transform.DOMoveZ(targetWorldPos.z, anim.RiseDuration).SetEase(Ease.OutCubic));
            moveSeq.Join(transform.DOMoveY(anim.ApexY, anim.RiseDuration).SetEase(Ease.OutQuad));

            // 2. 最高點短暫滯空停頓（蓄力感）
            if (anim.HangDuration > 0f)
                moveSeq.Append(transform.DOMoveY(anim.ApexY + 0.08f, anim.HangDuration).SetEase(Ease.OutSine));
                //moveSeq.AppendInterval(anim.HangDuration);

            // 3. 垂直加速重擊著陸
            moveSeq.Append(transform.DOMoveY(targetWorldPos.y, anim.FallDuration).SetEase(Ease.InQuart));
        }
        else
        {
            // 一般移動：維持原本的流暢拋物線
            float totalDuration = anim.RiseDuration + anim.FallDuration;

            Sequence ySeq = DOTween.Sequence();
            ySeq.Append(transform.DOMoveY(anim.ApexY, anim.RiseDuration).SetEase(Ease.OutQuad));
            ySeq.Append(transform.DOMoveY(targetWorldPos.y, anim.FallDuration).SetEase(Ease.InCubic));

            moveSeq.Join(transform.DOMoveX(targetWorldPos.x, totalDuration).SetEase(Ease.InOutSine));
            moveSeq.Join(transform.DOMoveZ(targetWorldPos.z, totalDuration).SetEase(Ease.InOutSine));
            moveSeq.Join(ySeq);
        }

        moveSeq.OnKill(() => IsMoving = false);
        return moveSeq;
    }

    // 戰鬥跳躍
    public Tween DOJumpTo(Vector3 targetWorldPos, float jumpPower, int numJumps, float duration)
    {
        KillImpactJolt();
        IsMoving = true;
        _facing.DOFaceTowards(targetWorldPos, 0.1f);
        return transform.DOJump(targetWorldPos, jumpPower, numJumps, duration)
            .OnKill(() => IsMoving = false);
    }

    /// <summary>
    /// 盤面受震時的剛體彈跳與微傾（只動畫化 _visualRoot，不影響根節點 Collider 與 PieceFacing）
    /// </summary>
    public Tween DOImpactJolt(
        float worldHeight,
        float tiltAngle,
        Vector3 worldPushDir,
        float duration,
        float delay = 0f)
    {
        if (_visualRoot == null || IsMoving) return null;

        KillImpactJolt();

        // 1. 換算為根節點本地高度，避免受 PieceVisualSize 縮放影響
        float scaleY = Mathf.Max(Mathf.Abs(transform.lossyScale.y), 0.001f);
        float localHeight = worldHeight / scaleY;

        // 2. 計算背離震央的傾斜目標旋轉（在根節點本地空間計算）
        Vector3 localDir = transform.InverseTransformDirection(worldPushDir);
        localDir.y = 0f;
        if (localDir.sqrMagnitude < 0.0001f) localDir = Vector3.forward;
        localDir.Normalize();

        Vector3 tiltAxis = Vector3.Cross(Vector3.up, localDir).normalized;
        Quaternion tiltedRot = Quaternion.AngleAxis(tiltAngle, tiltAxis) * _visualBaseLocalRot;

        // 3. 剛體節奏：快速彈起＋微傾，接著加速砸回桌面歸位
        float riseDuration = duration * 0.35f;
        float fallDuration = duration - riseDuration;

        Sequence seq = DOTween.Sequence().SetLink(gameObject);
        if (delay > 0f)
            seq.AppendInterval(delay);

        // 彈起與微傾
        seq.Append(_visualRoot.DOLocalMoveY(_visualBaseLocalPos.y + localHeight, riseDuration).SetEase(Ease.OutQuad));
        seq.Join(_visualRoot.DOLocalRotateQuaternion(tiltedRot, riseDuration).SetEase(Ease.OutQuad));

        // 加速落回桌面與回正
        seq.Append(_visualRoot.DOLocalMoveY(_visualBaseLocalPos.y, fallDuration).SetEase(Ease.InCubic));
        seq.Join(_visualRoot.DOLocalRotateQuaternion(_visualBaseLocalRot, fallDuration).SetEase(Ease.InQuad));

        seq.OnComplete(() =>
        {
            ResetVisualRootPose();
            _impactJoltSeq = null;
        });

        _impactJoltSeq = seq;
        return seq;
    }

    /// <summary>立即中止受震動畫並將 _visualRoot 精準歸位</summary>
    public void KillImpactJolt()
    {
        if (_impactJoltSeq != null)
        {
            _impactJoltSeq.Kill();
            _impactJoltSeq = null;
        }
        ResetVisualRootPose();
    }

    private void ResetVisualRootPose()
    {
        if (_visualRoot == null) return;
        _visualRoot.localPosition = _visualBaseLocalPos;
        _visualRoot.localRotation = _visualBaseLocalRot;
    }

    // 陣亡縮放消失
    public Tween DODie()
    {
        SetHovered(false);
        SetHeld(false);

        transform.DOKill();
        KillImpactJolt();
        IsMoving = false;

        // 1. 關閉碰撞體，避免死亡演出期間還能被滑鼠點到
        if (TryGetComponent<Collider>(out var col)) col.enabled = false;

        // 2. 取得棋子中心點（以世界座標計算）
        Vector3 center = transform.position + Vector3.up * 0.5f;
        Sequence seq = DOTween.Sequence().SetLink(gameObject);

        // 3. 讓每個分件往外彈飛
        foreach (var r in _renderers)
        {
            if (r == null) continue;
            Transform part = r.transform;

            // 用 bounds.center 避開 Maya 軸心在原點的問題
            Vector3 dir = (r.bounds.center - center);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Random.insideUnitSphere;
            dir = new Vector3(dir.x, 0f, dir.z).normalized;

            Vector3 targetPos = part.position + dir * Random.Range(0.4f, 0.9f);
            float jumpPower = Random.Range(0.3f, 0.7f);

            seq.Join(part.DOJump(targetPos, jumpPower, 1, 0.45f).SetEase(Ease.OutQuad));
            seq.Join(part.DOScale(Vector3.zero, 0.3f).SetDelay(0.2f).SetEase(Ease.InQuad));
        }

        // 4. 未來若加上溶解 Shader，在此 Join 一個 DOVirtual.Float(0f, 1f, 0.5f, ...) 推動 _DissolveAmount
        // 5. 在此 Instantiate 獨立的灰燼 Particle System Prefab

        seq.OnComplete(() => Destroy(gameObject));
        return seq;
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