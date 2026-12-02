using DG.Tweening;
using System;
using System.Collections;
using UnityEngine;
using Zenject;

public class PieceBattleStagingPresenter : IInitializable, IDisposable
{
    [Inject] private SignalBus _signalBus;
    [Inject] private CoroutineService _coroutineService;
    [Inject] private IPieceViewRegistry _viewRegistry;
    [Inject] private ICameraPresenter _cameraPresenter;

    #region Tuning
    private const float BattleOffsetDistance = 0.75f;
    private const float EnemyChargeDuration = 0.5f;
    private const float CameraBlendTime = 0.8f;
    private const float FaceOffHoldDuration = 0.4f;
    #endregion

    #region State
    private Coroutine _currentChargeSequence;
    private PieceID _pendingResetAttacker;
    private PieceID _pendingResetDefender;
    #endregion

    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);
        _signalBus.Subscribe<BattleStartSignal>(OnBattleStart);
        _signalBus.Subscribe<BattleResolveSignal>(OnBattleResolved);
        _signalBus.Subscribe<SceneTransitionCompletedSignal>(OnSceneTransitionCompleted);
    }

    public void Dispose()
    {
        StopChargeSequence();

        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
        _signalBus?.TryUnsubscribe<BattleStartSignal>(OnBattleStart);
        _signalBus?.TryUnsubscribe<BattleResolveSignal>(OnBattleResolved);
        _signalBus?.TryUnsubscribe<SceneTransitionCompletedSignal>(OnSceneTransitionCompleted);
    }
    #endregion

    #region Battle Session
    private void OnBattleReset(ForceBattleResetSignal signal)
    {
        StopChargeSequence();
        _pendingResetAttacker = null;
        _pendingResetDefender = null;
        _cameraPresenter.RequestDefaultMode();
    }

    private void OnBattleStart(BattleStartSignal signal)
    {
        Debug.Log($"[PieceViewRegistry] 戰鬥開始: {signal.AttackerId} vs {signal.DefenderId}");

        // 可以在這裡觸發戰鬥特效、鏡頭動畫等
        var attackerView = _viewRegistry.GetView(signal.AttackerId);
        var defenderView = _viewRegistry.GetView(signal.DefenderId);

        if (attackerView != null && defenderView != null)
        {
            Vector3 battleCenter = defenderView.transform.position;

            // 攻擊方：偏移到左側
            Vector3 attackerOffset = battleCenter + new Vector3(-0.75f, 0, -0.75f);
            attackerView.SetPosition(attackerOffset);

            // 防守方：偏移到右側
            Vector3 defenderOffset = battleCenter + new Vector3(0.75f, 0, 0.75f);
            defenderView.SetPosition(defenderOffset);

            if (attackerView.GetTeam() == Team.Black)
            {
                _coroutineService.StartCoroutine(PlayEnemyBattleChargeSequence(
                    attackerView,
                    attackerOffset,
                    defenderView.transform,
                    EnemyChargeDuration));
            }
            else
            {
                // 讓棋子面向對方
                attackerView.FaceTowards(defenderView.transform.position);
                defenderView.FaceTowards(attackerView.transform.position);
            }

            Debug.Log($"[PieceViewRegistry] 戰鬥站位就緒");
        }
    }

    private void OnBattleResolved(BattleResolveSignal signal)
    {
        Debug.Log($"[PieceVisualPresenter] 戰鬥結束，暫存重置名單，等待場景載入...");
        _pendingResetAttacker = signal.AttackerId;
        _pendingResetDefender = signal.DefenderId;
    }

    private void OnSceneTransitionCompleted(SceneTransitionCompletedSignal signal)
    {
        if (_pendingResetAttacker != null && _pendingResetDefender != null)
        {
            Debug.Log($"[PieceVisualPresenter] 戰鬥結束，重置棋子狀態");

            _viewRegistry.ResetPieceToTileCenter(_pendingResetAttacker);
            _viewRegistry.ResetPieceToTileCenter(_pendingResetDefender);

            // 清空暫存，避免重複觸發
            _pendingResetAttacker = null;
            _pendingResetDefender = null;
        }
    }
    #endregion

    #region private methods
    private void StopChargeSequence()
    {
        if (_currentChargeSequence == null) return;

        _coroutineService.StopCoroutine(_currentChargeSequence);
        _currentChargeSequence = null;
    }

    private IEnumerator PlayEnemyBattleChargeSequence(
        PieceView attackerView,
        Vector3 targetWorldPosition,
        Transform defenderTransform,
        float moveDuration)
    {
        float cameraBlendTime = 0.8f;

        // 1. 鏡頭切換為 Focus 鎖定攻擊的敵人
        _cameraPresenter.RequestEnemyFocusMode(attackerView.transform);
        yield return new WaitForSeconds(cameraBlendTime); // 給鏡頭飛過去的時間

        if (attackerView == null || attackerView.gameObject == null) yield break;

        // 2. 播放棋子衝刺到戰鬥位置的動畫
        yield return attackerView.transform.DOMove(targetWorldPosition, moveDuration).WaitForCompletion();

        // 3. 轉向面向防守者
        attackerView.FaceTowards(defenderTransform.position);
        yield return new WaitForSeconds(0.4f); // 稍微停頓，讓玩家看清楚雙方對峙

        // 4. 鏡頭歸位
        _cameraPresenter.RequestDefaultMode();
        yield return new WaitForSeconds(cameraBlendTime);

        // 5. 發射訊號，讓 MovementPhase 解除死鎖並進入 MainSecPhase！
        _signalBus.Fire<EnemyVisualMoveCompletedSignal>();
        _currentChargeSequence = null;
    }
    #endregion
}
