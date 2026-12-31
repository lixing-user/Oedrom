using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

public class PieceVisualPresenter : IInitializable, IDisposable
{
    #region Properties
    [Inject] private SignalBus _signalBus;
    [Inject] private CoroutineService _coroutineService;
    [Inject] private BoardContextId _myContextId;

    [Inject] private IPieceViewRegistry _viewRegistry;
    [Inject] private ICameraPresenter _cameraPresenter;
    [Inject] private PieceMoveAnimCalculator _moveAnimCalculator;

    [InjectOptional] private BoardSettings _settings;
    #endregion

    #region Tuning
    private const float SpawnAnimDuration = 0.4f;
    private const float HitPause = 0.1f;                 // 攻擊者落地 → 被吃開始之間的命中停頓
    private const float RemovalDuration = 0.6f;          // 需 >= DODie(0.5s) / 待命區跳躍(0.5s)
    private const float EnemyMoveCameraBlend = 0.5f;     // 敵方移動：等鏡頭鎖定
    private const float EnemyMoveSettleDelay = 0.5f;     // 敵方移動：落地後讓玩家看清結果

    private const float SpawnDropDuration = 0.42f;      // 高空砸地時長
    private const float SpawnBatchStagger = 0.045f;     // 同幀批次生成時，每顆錯開的起飛間隔
    private const float SpawnHeightOffset = 6.5f;       // 從目標高度往上抬升的起飛高度
    private const float SpawnTeamOffsetZ = 2.2f;        // 黑白雙方在 Z 軸錯開的起飛距離
    private const float SpawnTeamOffsetX = 1.2f;        // 黑白雙方在 X 軸微幅錯開
    private const float SpawnOriginJitter = 0.45f;      // 同陣營多顆生成時的微幅隨機散佈
    private const float SpawnImpactIntensity = 0.85f;   // 落地重擊強度（供 BoardPieceLandedSignal 使用）
    #endregion

    #region State
    // 敵方演出（移動 / 吃子）目前執行中的 Coroutine，重置時用來中斷
    private Coroutine _currentEnemySequence;

    // 敵方演出中的被吃者；中斷時要保底放行，避免被吃棋子永遠留在棋盤上
    private PieceRemovedSignal _currentEnemyVictim;

    // 被吃演出暫存：key = 被吃棋子所在格 = 攻擊者的目標格
    private readonly Dictionary<PiecePosition, PieceRemovedSignal> _pendingRemovals = new();
    private bool _flushScheduled;
    private int _lastSpawnFrame = -1;
    private int _spawnBatchIndex = 0;
    #endregion

    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<PieceMovedSignal>(OnPieceMoved);
        _signalBus.Subscribe<PiecesSwappedSignal>(OnPieceSwapped);
        _signalBus.Subscribe<PieceSpawnedSignal>(OnPieceSpawned);
        _signalBus.Subscribe<PieceRemovedSignal>(OnPieceRemoved);
        _signalBus.Subscribe<PieceRestoredSignal>(OnPieceRestored);
        _signalBus.Subscribe<PieceTeamChangedSignal>(OnPieceTeamChanged);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    public void Dispose()
    {
        StopEnemySequence();

        _signalBus?.TryUnsubscribe<PieceMovedSignal>(OnPieceMoved);
        _signalBus?.TryUnsubscribe<PiecesSwappedSignal>(OnPieceSwapped);
        _signalBus?.TryUnsubscribe<PieceSpawnedSignal>(OnPieceSpawned);
        _signalBus?.TryUnsubscribe<PieceRemovedSignal>(OnPieceRemoved);
        _signalBus?.TryUnsubscribe<PieceRestoredSignal>(OnPieceRestored);
        _signalBus?.TryUnsubscribe<PieceTeamChangedSignal>(OnPieceTeamChanged);
        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);

        _pendingRemovals.Clear();
        _currentEnemyVictim = null;
    }
    #endregion

    #region Signal Handlers
    private void OnPieceSpawned(PieceSpawnedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;

        var view = _viewRegistry.GetView(signal.PieceId);
        if (view == null)
        {
            Debug.LogWarning($"[PieceVisualPresenter] 找不到 PieceID {signal.PieceId} 對應的 View");
            return;
        }

        // 先同步資料與朝向
        view.SyncLogicalPosition();
        view.RefreshFacing();

        // 待命區棋子交由 StandbyZoneService 排版，不執行棋盤高空重擊
        var boardPos = view.GetPosition();
        if (boardPos == null || view.gameObject.layer == LayerMask.NameToLayer("Standby"))
            return;

        // 計算同幀批次序號：單顆生成（打牌）恆為 0；開局/重置批次生成會依序遞增
        if (Time.frameCount != _lastSpawnFrame)
        {
            _lastSpawnFrame = Time.frameCount;
            _spawnBatchIndex = 0;
        }
        int batchIndex = _spawnBatchIndex++;

        Vector3 targetWorldPos = _viewRegistry.GetWorldPosition(boardPos.X, boardPos.Y);
        Vector3 startWorldPos = CalculateSpawnStartPos(view.GetTeam(), targetWorldPos);
        float delay = batchIndex * SpawnBatchStagger;

        Tween dropTween = view.DOSpawnSlamFrom(startWorldPos, targetWorldPos, SpawnDropDuration, delay);

        // 僅批次中的第一顆（以及所有單獨打牌生成的棋子）觸發落地重擊回饋，避免開局畫面瘋狂搖晃
        if (batchIndex == 0)
        {
            WithLanding(
                dropTween,
                signal.PieceId,
                view.GetPieceType(),
                targetWorldPos,
                SpawnImpactIntensity,
                isCapture: false);
        }
    }
    private Vector3 CalculateSpawnStartPos(Team team, Vector3 targetWorldPos)
    {
        Vector3 center = _settings != null ? _settings.BoardCenter : Vector3.zero;

        // 白方從下方偏左上方飛入，黑方從上方偏右上方飛入
        float sideSign = team == Team.White ? -1f : 1f;
        float jitterX = UnityEngine.Random.Range(-SpawnOriginJitter, SpawnOriginJitter);
        float jitterZ = UnityEngine.Random.Range(-SpawnOriginJitter, SpawnOriginJitter);

        return new Vector3(
            center.x + sideSign * SpawnTeamOffsetX + jitterX,
            Mathf.Max(center.y, targetWorldPos.y) + SpawnHeightOffset,
            center.z + sideSign * SpawnTeamOffsetZ + jitterZ
        );
    }

    private void OnPieceMoved(PieceMovedSignal signal)
    {
        if (signal.ContextId != _myContextId)
            return;

        Debug.Log($"[PieceViewRegistry] 收到 PieceMovedSignal: {signal.PieceId}");
        var view = _viewRegistry.GetView(signal.PieceId);
        if (view == null) return;

        if (view.IsCaptured() || view.gameObject.layer == LayerMask.NameToLayer("Standby"))
        {
            Debug.Log($"[PieceViewRegistry] 棋子 {signal.PieceId} 進入待命區");
            return;
        }

        var boardPos = view.GetPosition();
        if (boardPos == null)
        {
            Debug.LogError($"[PieceViewRegistry] PieceView {signal.PieceId} 的 Position 為 null");
            return;
        }

        Vector3 worldPos = _viewRegistry.GetWorldPosition(boardPos.X, boardPos.Y);
        bool isEnemy = view.GetTeam() == Team.Black;

        PieceRemovedSignal victim = TakePendingRemoval(signal.ToPosition);
        bool isCapture = victim != null;

        MoveAnimParams anim = _moveAnimCalculator.Calculate(view.transform.position, worldPos, isEnemy, isCapture);
       
        float moveDist = Vector2.Distance(
            new Vector2(view.transform.position.x, view.transform.position.z),
            new Vector2(worldPos.x, worldPos.z));
        float moveIntensity = Mathf.InverseLerp(1f, 8f, moveDist);

        if (isEnemy)
        {
            StopEnemySequence();
            _currentEnemySequence = _coroutineService.StartCoroutine(
                PlayEnemyMoveSequence(view, worldPos, anim, moveIntensity, victim));
        }
        else if (!isCapture)
        {
            WithLanding(
                view.DOMoveArcTo(worldPos, anim),
                signal.PieceId,
                view.GetPieceType(),
                worldPos,
                moveIntensity,
                isCapture: false);
        }
        else
        {
            // 玩家吃子：移動 → 落地停頓 → 被吃演出
            _coroutineService.StartCoroutine(
                PlayMoveThenRemoval(view, worldPos, anim, moveIntensity, victim));
        }

        view.SyncLogicalPosition();
    }


    private void OnPieceRemoved(PieceRemovedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;

        Debug.Log($"[PieceVisualPresenter] 收到 PieceRemovedSignal（暫存）: {signal.PieceId}");

        if (signal.Position == null)
        {
            PresentRemoval(signal);
            return;
        }

        // 同一格同一幀出現兩筆：先放掉舊的，避免遺失
        if (_pendingRemovals.TryGetValue(signal.Position, out var older))
            PresentRemoval(older);

        _pendingRemovals[signal.Position] = signal;

        if (!_flushScheduled)
        {
            _flushScheduled = true;
            _coroutineService.StartCoroutine(FlushPendingNextFrame());
        }
    }


    private void OnPieceRestored(PieceRestoredSignal signal)
    {
        if (signal.ContextId != _myContextId) return;

        var view = _viewRegistry.GetView(signal.PieceId);
        var boardPos = view != null ? view.GetPosition() : null;
        if (boardPos == null) return;

        view.SetLayer("Pieces");
        view.RestoreTeamMaterial();
        // 重置陣營面向 (白方朝前，黑方朝後，確保從待命區拿出來不會東倒西歪)
        view.RefreshFacing();

        view.SyncLogicalPosition();


        Vector3 target = _viewRegistry.GetWorldPosition(boardPos.X, boardPos.Y);
        ChessPieceType pieceType = view.GetPieceType();

        view.DOReturnSlam(target, () =>
            _signalBus.Fire(new BoardPieceLandedSignal(
                signal.PieceId, false, _myContextId, target, pieceType, 1f)));
        Debug.Log($"[PieceVisualPresenter] 棋子 {signal.PieceId} 視覺已精準同步至棋盤 {signal.Position}");
    }


    private void OnPieceTeamChanged(PieceTeamChangedSignal signal)
    {
        var view = _viewRegistry.GetView(signal.PieceId);
        if (view != null)
        {
            view.UpdateTeamVisual(signal.NewTeam);
            Debug.Log($"[PieceViewRegistry] 更新棋子 {signal.PieceId} 視覺為 {signal.NewTeam} 陣營");
        }
    }


    private void OnPieceSwapped(PiecesSwappedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;

        Debug.Log($"[PieceViewRegistry] 收到 PiecesSwappedSignal: {signal.FirstPieceId} <-> {signal.SecondPieceId}");
        var view1 = _viewRegistry.GetView(signal.FirstPieceId);
        var view2 = _viewRegistry.GetView(signal.SecondPieceId);
        if (view1 != null && view2 != null)
        {
            Vector3 tempPos = view1.transform.position;
            view1.SetPosition(view2.transform.position);
            view2.SetPosition(tempPos);
            Debug.Log($"[PieceViewRegistry] 交換位置完成: {signal.FirstPieceId} <-> {signal.SecondPieceId}");
        }
        else
        {
            Debug.LogWarning($"[PieceViewRegistry] 找不到對應的 View 進行交換");
        }
    }

    private void OnBattleReset(ForceBattleResetSignal signal)
    {
        Debug.Log("[PieceVisualPresenter] 收到重置訊號，中斷進行中的視覺動畫序列");

        StopEnemySequence();

        if (_currentEnemyVictim != null)
            PresentRemoval(_currentEnemyVictim);
        FlushPendingRemovals();

        _cameraPresenter.RequestDefaultMode();
    }
    #endregion

    #region Enemy Move Sequence
    private void StopEnemySequence()
    {
        if (_currentEnemySequence == null) return;

        _coroutineService.StopCoroutine(_currentEnemySequence);
        _currentEnemySequence = null;
    }

    private IEnumerator PlayEnemyMoveSequence(PieceView view, Vector3 targetWorldPosition, MoveAnimParams anim, float moveIntensity, PieceRemovedSignal victim)
    {
        _currentEnemyVictim = victim;
        // --- 步驟 1：鏡頭切換為 TopView 鎖定敵人 ---
        _cameraPresenter.RequestEnemyFocusMode(view.transform);

        // 給鏡頭一點時間飛過去鎖定目標 (時間長度建議與 Cinemachine Brain 的 Default Blend Time 一致)
        yield return new WaitForSeconds(EnemyMoveCameraBlend);

        // 甦醒後，確認 view 是否還存活。如果不存活，直接中斷協程！
        if (view == null || view.gameObject == null)
        {
            if (victim != null) PresentRemoval(victim);
            _currentEnemySequence = null;
            yield break;
        }

        // --- 步驟 2：播放棋子移動動畫 ---
        yield return PlayMoveThenRemoval(view, targetWorldPosition, anim, moveIntensity, victim);

        // --- 步驟 3：移動完畢，稍微停留讓玩家看清楚結果 ---
        yield return new WaitForSeconds(EnemyMoveSettleDelay);

        // --- 步驟 4：鏡頭歸位 ---
        _cameraPresenter.RequestDefaultMode();
        _signalBus.Fire<EnemyVisualMoveCompletedSignal>();
        _currentEnemySequence = null;
    }
    #endregion

    #region 被吃演出（暫存 / 放行）
    private PieceRemovedSignal TakePendingRemoval(PiecePosition position)
    {
        if (position == null) return null;
        if (!_pendingRemovals.TryGetValue(position, out var pending)) return null;

        _pendingRemovals.Remove(position);
        return pending;
    }

    // Zenject Signal 預設同步：同一批事件的 handler 會在同一幀跑完，
    // 所以下一幀還留在暫存裡的，就是沒有攻擊者認領的。
    private IEnumerator FlushPendingNextFrame()
    {
        yield return null;
        _flushScheduled = false;
        FlushPendingRemovals();
    }

    private void FlushPendingRemovals()
    {
        if (_pendingRemovals.Count == 0) return;

        var list = _pendingRemovals.Values.ToList();
        _pendingRemovals.Clear();
        foreach (var removal in list)
            PresentRemoval(removal);
    }

    /// <summary>真正播放「被吃」：銷毀或移至待命區，並通知待命區協作者開始排列。</summary>
    private void PresentRemoval(PieceRemovedSignal signal)
    {
        if (_currentEnemyVictim == signal) _currentEnemyVictim = null;

        var view = _viewRegistry.GetView(signal.PieceId);
        if (view != null)
        {
            switch (signal.Mode)
            {
                case CaptureMode.Remove:
                    view.DODie();
                    _viewRegistry.UnregisterView(signal.PieceId);
                    Debug.Log($"[PieceVisualPresenter] 棋子 {signal.PieceId} 已永久銷毀");
                    break;

                case CaptureMode.ToStandby:
                    view.SetLayer("Standby");   // 進入待命區：換 Layer，不銷毀
                    view.RefreshFacing();       // Capture() 已將 IsReversed 歸零，朝向要跟著回到預設
                    Debug.Log($"[PieceVisualPresenter] 棋子 {signal.PieceId} Layer 已改為 Standby");
                    break;

                default:
                    Debug.LogWarning($"[PieceVisualPresenter] 未處理的 CaptureMode: {signal.Mode}");
                    break;
            }

            view.SyncLogicalPosition();
        }

        // 即使 view 已不存在也要發，讓待命區的排列保持正確
        _signalBus.Fire(new PieceRemovalPresentedSignal(signal.PieceId, signal.Team, signal.Mode, _myContextId));
    }

    /// <summary>先移動、落地、命中停頓，再播被吃。</summary>
    private IEnumerator PlayMoveThenRemoval(
     PieceView view,
     Vector3 worldPos,
     MoveAnimParams anim,
     float moveIntensity,
     PieceRemovedSignal victim)
    {
        PieceID pieceId = view.GetModelId();
        ChessPieceType pieceType = view.GetPieceType();
        bool isCapture = victim != null;

        yield return WithLanding(
                  view.DOMoveArcTo(worldPos, anim),
                  pieceId, pieceType, worldPos, moveIntensity, isCapture)
              .WaitForCompletion();

        if (victim == null) yield break;

        yield return new WaitForSeconds(HitPause);
        PresentRemoval(victim);
        yield return new WaitForSeconds(RemovalDuration);
    }

    private Tween WithLanding(
        Tween tween,
        PieceID pieceId,
        ChessPieceType pieceType,
        Vector3 landingWorldPos,
        float moveIntensity,
        bool isCapture)
    {
        tween.onComplete += () =>
            _signalBus.Fire(new BoardPieceLandedSignal(
                pieceId, isCapture, _myContextId, landingWorldPos, pieceType, moveIntensity));
        return tween;
    }
    #endregion
}

#region Signals
/// <summary>
/// Presenter 通知：被吃棋子的演出「現在開始」。
/// 待命區等協作者聽這個，而不是聽 PieceRemovedSignal，才能等到攻擊者落地後才排列。
/// 記得在 Installer 宣告：Container.DeclareSignal&lt;PieceRemovalPresentedSignal&gt;();
/// </summary>
public class PieceRemovalPresentedSignal
{
    public PieceID PieceId { get; }
    public Team Team { get; }
    public CaptureMode Mode { get; }
    public BoardContextId ContextId { get; }

    public PieceRemovalPresentedSignal(
        PieceID pieceId,
        Team team, 
        CaptureMode mode,
        BoardContextId contextId)
    {
        PieceId = pieceId;
        Team = team;
        Mode = mode;
        ContextId = contextId;
    }
}

public class BoardPieceLandedSignal
{
    public PieceID PieceId { get; }
    public bool IsCapture { get; }
    public BoardContextId ContextId { get; }

    // 供物理衝擊表現（塵土、震波、鏡頭微震）使用
    public Vector3 WorldPosition { get; }
    public ChessPieceType PieceType { get; }
    public float MoveIntensity { get; } // 0 ~ 1，移動距離越遠數值越高
    public BoardPieceLandedSignal(
         PieceID pieceId,
         bool isCapture,
         BoardContextId contextId,
         Vector3 worldPosition = default,
         ChessPieceType pieceType = ChessPieceType.None,
         float moveIntensity = 0.5f)
    {
        PieceId = pieceId;
        IsCapture = isCapture;
        ContextId = contextId;
        WorldPosition = worldPosition;
        PieceType = pieceType;
        MoveIntensity = Mathf.Clamp01(moveIntensity);
    }
}
#endregion