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
    #endregion

    #region Tuning
    private const float SpawnAnimDuration = 0.4f;
    private const float HitPause = 0.1f;                 // 攻擊者落地 → 被吃開始之間的命中停頓
    private const float RemovalDuration = 0.6f;          // 需 >= DODie(0.5s) / 待命區跳躍(0.5s)
    private const float EnemyMoveCameraBlend = 0.5f;     // 敵方移動：等鏡頭鎖定
    private const float EnemyMoveSettleDelay = 0.5f;     // 敵方移動：落地後讓玩家看清結果
    #endregion

    #region State
    // 敵方演出（移動 / 吃子）目前執行中的 Coroutine，重置時用來中斷
    private Coroutine _currentEnemySequence;

    // 敵方演出中的被吃者；中斷時要保底放行，避免被吃棋子永遠留在棋盤上
    private PieceRemovedSignal _currentEnemyVictim;

    // 被吃演出暫存：key = 被吃棋子所在格 = 攻擊者的目標格
    private readonly Dictionary<PiecePosition, PieceRemovedSignal> _pendingRemovals = new();
    private bool _flushScheduled;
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
        Debug.Log($"[PieceViewRegistry] 收到 PieceSpawnedSignal: {signal.PieceId}");

        if (view == null)
        {
            Debug.LogWarning($"[PieceVisualPresenter] 找不到 PieceID {signal.PieceId} 對應的 View");
            return;
        }

        // 新生成的棋子播放彈出動畫
        view.transform.localScale = Vector3.zero;
        view.transform.DOScale(view.GetTargetScale(), SpawnAnimDuration).SetEase(Ease.OutBack);

        view.SyncLogicalPosition();
        view.RefreshFacing();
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
        MoveAnimParams anim = _moveAnimCalculator.Calculate(view.transform.position, worldPos, isEnemy);
        PieceRemovedSignal victim = TakePendingRemoval(signal.ToPosition);

        if (isEnemy)
        {
            StopEnemySequence();
            _currentEnemySequence = _coroutineService.StartCoroutine(
                PlayEnemyMoveSequence(view, worldPos, anim, victim));
        }
        else if (victim == null)
        {
            // 一般移動：直接播放拋物線
            view.DOMoveArcTo(worldPos, anim.ApexY, anim.Duration, anim.RiseRatio);
        }
        else
        {
            // 玩家吃子：移動 → 落地停頓 → 被吃演出
            _coroutineService.StartCoroutine(PlayMoveThenRemoval(view, worldPos, anim, victim));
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
        if (view == null) return;

        // 2. 獲取棋盤該格子的精確世界座標
        //Vector3 targetWorldPos = _viewRegistry.GetWorldPosition(signal.Position.X, signal.Position.Y);

        // 3. 恢復為棋子專用的 Layer 
        // (如果在待命區時為了避免點擊衝突改過 Layer，這裡必須改回來，否則後續會點不到)
        view.gameObject.layer = LayerMask.NameToLayer("Pieces");

        // 4. 重置陣營面向 (白方朝前，黑方朝後，確保從待命區拿出來不會東倒西歪)
        view.RefreshFacing();

        // 5. 執行短暫的平滑校正動畫，確保它完美貼合在格子正中央
        //view.transform.DOMove(targetWorldPos, 0.2f).SetEase(DG.Tweening.Ease.OutQuad);

        view.SyncLogicalPosition();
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

    private IEnumerator PlayEnemyMoveSequence(PieceView view, Vector3 targetWorldPosition, MoveAnimParams anim, PieceRemovedSignal victim)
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
        //yield return view.DOMoveArcTo(
        //     targetWorldPosition,
        //     anim.ApexY,
        //     anim.Duration,
        //     anim.RiseRatio
        // ).WaitForCompletion();
        yield return PlayMoveThenRemoval(view, targetWorldPosition, anim, victim);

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
        _signalBus.Fire(new PieceRemovalPresentedSignal(signal.PieceId, signal.Team, signal.Mode));
    }

    /// <summary>先移動、落地、命中停頓，再播被吃。</summary>
    private IEnumerator PlayMoveThenRemoval(
        PieceView view,
        Vector3 worldPos,
        MoveAnimParams anim,
        PieceRemovedSignal victim)
    {
        yield return view.DOMoveArcTo(worldPos, anim.ApexY, anim.Duration, anim.RiseRatio)
                         .WaitForCompletion();   // tween 被 Kill 時也會繼續往下走

        if (victim == null) yield break;

        yield return new WaitForSeconds(HitPause);
        PresentRemoval(victim);
        yield return new WaitForSeconds(RemovalDuration);
    }
    #endregion
}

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

    public PieceRemovalPresentedSignal(PieceID pieceId, Team team, CaptureMode mode)
    {
        PieceId = pieceId;
        Team = team;
        Mode = mode;
    }
}