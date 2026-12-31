using System;
using System.Collections;
using UnityEngine;
using Zenject;

public class TutorialStepRunner : MonoBehaviour
{
    [Inject] private SignalBus _signalBus;

    [Inject] private PendingTutorialContext _pendingContext;

    [Inject] private SceneGameActionContext _microContext;
    private Coroutine _currentRoutine;

    // 紀錄當前正在執行的序列，以便重置時可以重新啟動
    private string _currentSequenceId;
    private TutorialStep[] _currentSteps;

    // 每次啟動 / 中斷序列就 +1。Coroutine 內部用它判斷「自己是否已過期」，
    // 避免 Action 同步觸發新序列時，舊 Coroutine 還繼續往下跑（幽靈步驟）。
    private int _runId;

    // 已 OnStart 但尚未 OnExit 的條件。序列被中斷時，靠它補做 OnExit，避免條件殘留訂閱 / 狀態。
    private MicroConditionSO[] _activeCompletion;
    private MicroConditionSO[] _activeFailure;

    public bool IsRunning => _currentRoutine != null || (_pendingContext != null && _pendingContext.HasPending);

    void Awake()
    {
        _signalBus.Subscribe<PlayTutorialSequenceSignal>(BeginSequence);
        _signalBus.Subscribe<SceneTransitionCompletedSignal>(OnSceneTransitionCompleted);
        _signalBus.Subscribe<BattleResetCompletedSignal>(OnBattleResetCompleted);
    }

    void Start()
    {
        StartCoroutine(DelayedCheckPendingTutorial());
    }

    private IEnumerator DelayedCheckPendingTutorial()
    {
        // 讓出一個 Frame，確保所有腳本的 Awake 和 Start 都執行完畢。
        // 不用 WaitForEndOfFrame：App 在背景 / 沒有渲染時它不會恢復，pending 教學就永遠不會被接手。
        yield return null;

        CheckPendingTutorial();
    }

    void OnDestroy()
    {
        // 先退訂：後面任何一步丟例外，都不會留下殘存訂閱去呼叫已銷毀的物件
        if (_signalBus != null)
        {
            _signalBus.Unsubscribe<PlayTutorialSequenceSignal>(BeginSequence);
            _signalBus.Unsubscribe<SceneTransitionCompletedSignal>(OnSceneTransitionCompleted);
            _signalBus.Unsubscribe<BattleResetCompletedSignal>(OnBattleResetCompleted);
        }

        StopCurrentRun(); // 補做當前步驟的 OnExit
        _microContext?.Global?.TutorialOverrideService?.ClearRestrictions();
    }

    #region 啟動 / 中斷

    private void StartRun(string sequenceId, TutorialStep[] steps)
    {
        if (steps == null || steps.Length == 0)
        {
            Debug.LogWarning($"[TutorialStepRunner] 序列 {sequenceId} 沒有任何步驟，已忽略。");
            return;
        }

        StopCurrentRun();

        _currentSequenceId = sequenceId;
        _currentSteps = steps;

        int runId = _runId;
        Coroutine routine = StartCoroutine(RunSequence(sequenceId, steps, runId));

        // StartCoroutine 會同步跑到第一個 yield；若期間已有更新的序列接手，就不要覆蓋它的 handle
        if (runId == _runId) _currentRoutine = routine;
    }

    private void StopCurrentRun()
    {
        _runId++; // 讓正在（甚至正在同步執行中）的舊 Coroutine 全部過期

        if (_currentRoutine != null)
        {
            StopCoroutine(_currentRoutine);
            _currentRoutine = null;
        }

        CleanupActiveStep();
    }

    private void AbortCurrentSequence(int runId)
    {
        if (runId != _runId) return;

        CleanupActiveStep();
        _microContext.Global.TutorialOverrideService?.ClearRestrictions();

        _currentRoutine = null;
        _currentSequenceId = null; // 出錯的序列不要被 Reset 無限重啟
        _currentSteps = null;
    }

    #endregion

    #region 事件處理

    private void CheckPendingTutorial()
    {
        if (_pendingContext == null || !_pendingContext.HasPending) return;

        string seqId = _pendingContext.SequenceId;
        TutorialStep[] steps = _pendingContext.Steps;

        // 讀取後立刻清空佈告欄，避免重複執行 (Consume)
        _pendingContext.Consume();

        Debug.Log($"[TutorialStepRunner] 場景載入完畢，接手執行跨場景排程: {seqId}");

        // 同時會記錄到 _currentSequenceId / _currentSteps，讓跨場景教學也能被回溯機制讀取
        StartRun(seqId, steps);
    }

    private void BeginSequence(PlayTutorialSequenceSignal signal)
    {
        if (!this.isActiveAndEnabled)
        {
            Debug.LogWarning($"[TutorialStepRunner] Runner 未啟用，教學序列 {signal.SequenceId} 被忽略。");
            return;
        }

        StartRun(signal.SequenceId, signal.Steps);
    }

    private void OnSceneTransitionCompleted()
    {
        if (!this.isActiveAndEnabled) return;
        // 為了安全起見，同樣延遲一幀檢查，確保其他依賴都初始化完畢
        StartCoroutine(DelayedCheckPendingTutorial());
    }

    private void OnBattleResetCompleted(BattleResetCompletedSignal signal)
    {
        if (!this.isActiveAndEnabled || _currentSteps == null) return;

        Debug.Log("[TutorialStepRunner] 偵測到盤面已重置，重新啟動當前教學序列！");

        // StartRun 內會先 StopCurrentRun（停舊 Coroutine + 補 OnExit），再從頭執行
        StartRun(_currentSequenceId, _currentSteps);
    }

    #endregion

    IEnumerator RunSequence(string sequenceId, TutorialStep[] steps, int runId)
    {
        _microContext.Global.TutorialOverrideService?.ClearRestrictions();

        for (int i = 0; i < steps.Length; i++)
        {
            TutorialStep step = steps[i];
            string stepLabel = $"{step.stepId}";

            // --- 先登記為「作用中」再 Init：被中斷 / 例外時都能補上 OnExit ---
            _activeCompletion = step._completionConditions;
            _activeFailure = step._failureConditions;
            InitConditions(step._completionConditions, stepLabel);
            InitConditions(step._failureConditions, stepLabel);

            // 1. 進入動作 (例如高亮)
            Debug.Log($"[Tutorial] 步驟 {stepLabel}：執行 actionsOnStart");
            ExecuteActions(step._actionsOnStart);
            if (runId != _runId) yield break; // Action 同步觸發了新序列 / 重置，自己已過期
            yield return null;

            bool hasCompletion = HasValidCondition(step._completionConditions);
            bool hasFailure = HasValidCondition(step._failureConditions);

            bool isStepCompleted = false;
            bool isStepFailed = false;

            if (!hasCompletion && !hasFailure)
            {
                // 原本這種步驟會永遠卡住且沒有任何訊息
                Debug.LogWarning($"[Tutorial] 步驟 {stepLabel} 沒有任何有效的成功 / 失敗條件，直接視為完成。");
                isStepCompleted = true;
            }

            // --- 雙向檢查迴圈 ---
            while (!isStepCompleted && !isStepFailed)
            {
                if (runId != _runId) yield break;

                if (!TryEvaluate(step._completionConditions, out isStepCompleted) ||
                    !TryEvaluate(step._failureConditions, out isStepFailed))
                {
                    Debug.LogError($"[Tutorial] 步驟 {stepLabel} 的條件判定發生例外，已中止序列 {sequenceId}。");
                    AbortCurrentSequence(runId);
                    yield break;
                }

                if (!isStepCompleted && !isStepFailed)
                {
                    yield return null; // 兩者皆未達成，等待下一幀
                }
            }

            // 直接用迴圈內算好的結果，不要再呼叫一次 IsConditionMet（條件可能有副作用）
            Debug.Log($"[Tutorial] 步驟 {stepLabel} 迴圈結束：成功條件={isStepCompleted} | 失敗條件={isStepFailed}");
            CleanupActiveStep();

            // --- 處理失敗分支 ---
            if (isStepFailed)
            {
                Debug.Log($"[TutorialStepRunner] 步驟 {stepLabel} 失敗！觸發回溯機制。");

                if (step._actionsOnFailure == null || step._actionsOnFailure.Length == 0)
                {
                    Debug.LogWarning($"[TutorialStepRunner] 步驟 {stepLabel} 沒有 actionsOnFailure。" +
                                     "序列將停止，除非外部發出 BattleResetCompletedSignal，否則不會有人重啟它。");
                }

                ExecuteActions(step._actionsOnFailure);

                // 中斷當前的 Coroutine。等 Coordinator 重置完畢後，會透過 OnBattleResetCompleted 重新啟動
                yield break;
            }

            // --- 處理成功分支 ---
            ExecuteActions(step._actionsOnCompletion);
            if (runId != _runId) yield break;
        }

        // --- 序列正常結束 ---
        if (runId != _runId) yield break;

        // 一定要在通知外部「之前」清掉暫存：
        // MarkStepCompleted 可能同步觸發下一段教學 (BeginSequence)，
        // 若放在後面才清，會把新序列剛寫入的回溯資料一併清掉，之後的重置就無法重啟它。
        _currentRoutine = null;
        _currentSequenceId = null;
        _currentSteps = null;

        var progress = _microContext.Global.TutorialProgressService;
        if (progress != null)
        {
            Debug.Log($"[TutorialStepRunner] 微觀教學序列 {sequenceId} 結束，寫入進度！");
            progress.MarkStepCompleted(sequenceId);
        }
        else
        {
            Debug.LogWarning($"[TutorialStepRunner] TutorialProgressService 為 null，序列 {sequenceId} 的完成進度沒有被記錄。");
        }
    }

    #region Condition / Action 輔助

    private static bool HasValidCondition(MicroConditionSO[] conditions)
    {
        if (conditions == null) return false;
        foreach (var c in conditions)
        {
            if (c != null) return true;
        }
        return false;
    }

    private void InitConditions(MicroConditionSO[] conditions, string stepLabel)
    {
        if (conditions == null) return;

        foreach (var condition in conditions)
        {
            if (condition == null)
            {
                Debug.LogWarning($"[Tutorial] 步驟 {stepLabel} 的 Condition 陣列有空欄位，已略過。請檢查 Inspector。");
                continue;
            }

            try { condition.OnStart(_microContext); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    private void CleanupActiveStep()
    {
        // 先取出再清空：OnExit 若同步觸發重入，不會對同一批條件重複 OnExit
        var completion = _activeCompletion;
        var failure = _activeFailure;
        _activeCompletion = null;
        _activeFailure = null;

        CleanupConditions(completion);
        CleanupConditions(failure);
    }

    private void CleanupConditions(MicroConditionSO[] conditions)
    {
        if (conditions == null) return;

        foreach (var condition in conditions)
        {
            if (condition == null) continue;

            try { condition.OnExit(_microContext); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>
    /// 全部有效條件皆成立 → met = true。沒有有效條件 → met = false（維持原行為）。
    /// 回傳 false 代表判定過程發生例外。
    /// </summary>
    private bool TryEvaluate(MicroConditionSO[] conditions, out bool met)
    {
        met = false;
        if (!HasValidCondition(conditions)) return true;

        try
        {
            foreach (var condition in conditions)
            {
                if (condition == null) continue;
                if (!condition.IsConditionMet(_microContext)) return true; // 未達成，met 維持 false
            }

            met = true;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            return false;
        }
    }

    void ExecuteActions(MicroActionSO[] actions)
    {
        if (actions == null) return;

        foreach (var action in actions)
        {
            if (action == null)
            {
                Debug.LogWarning("[TutorialStepRunner] 發現空的 Action 欄位，已略過。請檢查 Inspector。");
                continue;
            }

            // 單一 Action 出錯不能讓整個序列在中途死掉（會留下鎖定 / 高亮等殘留狀態）
            try { action.Execute(_microContext); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    #endregion
}