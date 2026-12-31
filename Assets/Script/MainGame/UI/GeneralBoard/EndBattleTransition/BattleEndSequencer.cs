using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

#region Contract
/// <summary>
/// 戰鬥結束時的上下文。建立計畫時一次決定，之後不再變動。
/// </summary>
public readonly struct BattleEndContext
{
    public Team Winner { get; }
    public string Reason { get; }

    /// <summary>戰鬥類型。null 代表沒有戰鬥上下文（展演模式）。</summary>
    public BattleType? BattleKind { get; }

    public BattleEndContext(Team winner, string reason, BattleType? battleKind)
    {
        Winner = winner;
        Reason = reason;
        BattleKind = battleKind;
    }

    /// <summary>
    /// 是否有戰利品與追擊戰資格：白方勝，且不是 Loot / Event 戰鬥。
    /// Loot、Event 與一般戰鬥共用 Normal 場景，不能靠「場景有沒有這個面板」區分，
    /// 所以這條規則只在這裡寫一份，Reward 與 CBS 都問它。
    /// 沒有戰鬥上下文時 BattleKind 為 null，不會被排除（與原本 Resolution 的行為一致）。
    /// </summary>
    public bool IsRewardEligible =>
        Winner == Team.White &&
        BattleKind != BattleType.Loot &&
        BattleKind != BattleType.Event;
}

/// <summary>
/// 排序常數，避免各 Presenter 自己寫 magic number。
/// 數字之間留空隙，之後插入新面板不用改既有的值。
/// </summary>
public static class BattleEndOrder
{
    public const int Result = 10;
    public const int Reward = 20;
    public const int MGF = 40;
}

/// <summary>
/// 結算流程中的一個面板。由各 Presenter 實作並向 Sequencer 自註冊，
/// 場景沒有這個面板就不會註冊，等於不存在於計畫中。
/// </summary>
public interface IBattleEndStep
{
    int Order { get; }

    /// <summary>輪到這個面板露出前要播哪一張過場。null = 不播，直接切換。</summary>
    TransitionSlot? Slot { get; }

    /// <summary>這個面板這次要不要出現。條件（勝負、戰鬥類型、步數）放這裡。</summary>
    bool ShouldShow(BattleEndContext ctx);

    /// <summary>只會在開場過場完全遮住畫面時呼叫（由底層往上層依序打開）。</summary>
    void Show(BattleEndContext ctx);

    /// <summary>
    /// 過場撤除、輪到這個面板露出之後呼叫，面板內自己的進場演出放這裡。
    /// 這段演出丟例外時只會中止它自己；重置時會被中止。
    /// </summary>
    IEnumerator OnRevealed();

    /// <summary>
    /// 玩家關閉此面板後，由 Sequencer 在下一層過場遮住畫面時呼叫（最後一層則直接呼叫）。
    /// </summary>
    void Hide();

    /// <summary>重置時強制收乾淨。必須可以重複呼叫。</summary>
    void ForceClose();
}
#endregion

/// <summary>
/// 戰鬥結束後面板的統一排程：一次只顯示一個面板，之間用過場銜接。
/// 勝負判定仍由各場景的 Resolution 負責，鎖定與放行仍由 BattleResultGatekeeper 負責，
/// 這裡只負責「收到放行後，依序顯示哪些面板」。
/// </summary>
public class BattleEndSequencer : IInitializable, IDisposable
{
    [Inject] private SignalBus _signalBus;
    [Inject] private CoroutineService _coroutineService;
    [Inject] private BattleEndTransitionSet _transitions;
    [Inject] private BattleContextHolder _battleContext;

    private readonly List<IBattleEndStep> _steps = new List<IBattleEndStep>();
    private readonly List<IBattleEndStep> _activePlan = new List<IBattleEndStep>();

    private int _runId;        // 每次啟動或取消都會遞增，舊的 coroutine 靠它自己退出
    private int _currentIndex;
    private bool _running;
    private bool _isTransitioning;
    public bool IsRunning => _running;

    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<ShowGameEndUISignal>(OnGameEndUI);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnForceReset);
    }

    public void Dispose()
    {
        _signalBus.TryUnsubscribe<ShowGameEndUISignal>(OnGameEndUI);
        _signalBus.TryUnsubscribe<ForceBattleResetSignal>(OnForceReset);

        // 場景卸載時 view 可能已被銷毀，這裡只讓舊 coroutine 退出，不去碰任何 view
        _runId++;
        _running = false;
        _isTransitioning = false;
        _activePlan.Clear();
    }
    #endregion

    #region Step Registration
    public void Register(IBattleEndStep step)
    {
        if (step != null && !_steps.Contains(step))
            _steps.Add(step);
    }

    public void Unregister(IBattleEndStep step)
    {
        _steps.Remove(step);
    }
    #endregion

    #region Signal Handlers
    private void OnGameEndUI(ShowGameEndUISignal signal)
    {
        // Gatekeeper 解鎖時會連續放行佇列中的多筆信號，只接第一筆
        if (_running)
        {
            Debug.Log("[BattleEndSequencer] 流程進行中，忽略重複的 ShowGameEndUISignal");
            return;
        }

        var ctx = new BattleEndContext(
            signal.WinnerTeam,
            signal.Reason,
            _battleContext.CurrentBattle?.BattleType);

        var plan = _steps
            .Where(IsAlive)
            .Where(s => SafeShouldShow(s, ctx))
            .OrderBy(s => s.Order)
            .ToList();

        if (plan.Count == 0)
        {
            Debug.Log("[BattleEndSequencer] 本場景沒有需要顯示的結算面板");
            return;
        }

        Debug.Log($"[BattleEndSequencer] 開始結算流程，共 {plan.Count} 個面板，勝利方: {ctx.Winner}");

        _running = true;
        _isTransitioning = true;
        _activePlan.Clear();
        _currentIndex = 0;

        _coroutineService.StartCoroutine(BeginSequence(++_runId, plan, ctx));
    }

    private void OnForceReset(ForceBattleResetSignal signal)
    {
        Cancel();
    }
    #endregion

    #region Step Control
    /// <summary>
    /// 玩家按下關閉時由 Presenter 呼叫。面板不再自己隱藏，統一交給 Sequencer 處理過場與收起。
    /// </summary>
    public void RequestClose(IBattleEndStep step)
    {
        if (step == null) return;

        // 若不在 Sequencer 流程中（防呆），直接收起該面板
        if (!_running)
        {
            SafeHide(step, step.GetType().Name);
            return;
        }

        if (_isTransitioning) return;
        if (_currentIndex >= _activePlan.Count || _activePlan[_currentIndex] != step) return;

        int nextIndex = _currentIndex + 1;

        // 最後一層：沒有下一層就直接收起，不播過場
        if (nextIndex >= _activePlan.Count)
        {
            string label = $"({_currentIndex + 1}/{_activePlan.Count}) {step.GetType().Name}";
            Debug.Log($"[BattleEndSequencer] {label}：最後一層直接收起，結算流程完成");
            SafeHide(step, label);
            _activePlan.Clear();
            _running = false;
            return;
        }

        // 還有下一層：播下一層的過場，遮住時收起這一層，再撤除露出下一層
        _isTransitioning = true;
        _coroutineService.StartCoroutine(AdvanceToNext(_runId, step, _activePlan[nextIndex], nextIndex));
    }
    #endregion

    #region Run
    private IEnumerator BeginSequence(int id, List<IBattleEndStep> plan, BattleEndContext ctx)
    {
        try
        {
            IBattleEndStep topStep = plan[0];
            ITransitionPlayer cover = GetCover(topStep);

            // 1. 播最上層面板的過場蓋上
            if (cover != null)
            {
                Debug.Log($"[BattleEndSequencer] 開場過場蓋上 ({topStep.GetType().Name})");
                yield return Guard(cover.PlayIn(), $"{topStep.GetType().Name}.PlayIn", id);
                if (id != _runId) yield break;
            }

            // 2. 在完全遮住時，由下往上（底層到頂層）一次打開所有面板
            for (int i = plan.Count - 1; i >= 0; i--)
            {
                IBattleEndStep step = plan[i];
                string label = $"({i + 1}/{plan.Count}) {step.GetType().Name}";
                Debug.Log($"[BattleEndSequencer] {label}：預先打開面板");

                if (SafeShow(step, ctx, label))
                {
                    _activePlan.Insert(0, step); // 維持 index 0 = 最上層
                }
            }

            // 3. 撤除過場
            if (cover != null)
            {
                yield return Guard(cover.PlayOut(), $"{topStep.GetType().Name}.PlayOut", id);
                if (id != _runId) yield break;
                cover.Cancel();
            }

            if (_activePlan.Count == 0)
            {
                _running = false;
                yield break;
            }

            // 4. 觸發最上層面板的進場演出
            _currentIndex = 0;
            IBattleEndStep exposed = _activePlan[0];
            _coroutineService.StartCoroutine(Guard(exposed.OnRevealed(), $"{exposed.GetType().Name}.OnRevealed", id));
        }
        finally
        {
            if (id == _runId)
            {
                _isTransitioning = false;
                if (_transitions != null) _transitions.CancelAll();
            }
        }
    }

    private IEnumerator AdvanceToNext(int id, IBattleEndStep currentStep, IBattleEndStep nextStep, int nextIndex)
    {
        try
        {
            string currentLabel = $"({_currentIndex + 1}/{_activePlan.Count}) {currentStep.GetType().Name}";
            string nextLabel = $"({nextIndex + 1}/{_activePlan.Count}) {nextStep.GetType().Name}";
            ITransitionPlayer cover = GetCover(nextStep);

            // 1. 播下一層面板的過場蓋上
            if (cover != null)
            {
                Debug.Log($"[BattleEndSequencer] {nextLabel}：過場蓋上");
                yield return Guard(cover.PlayIn(), $"{nextLabel}.PlayIn", id);
                if (id != _runId) yield break;
            }

            // 2. 在完全遮住時收起當前層，露出已經在底下的下一層
            Debug.Log($"[BattleEndSequencer] {currentLabel}：收起面板，露出 {nextLabel}");
            SafeHide(currentStep, currentLabel);
            _currentIndex = nextIndex;

            // 3. 撤除過場
            if (cover != null)
            {
                yield return Guard(cover.PlayOut(), $"{nextLabel}.PlayOut", id);
                if (id != _runId) yield break;
                cover.Cancel();
            }

            // 4. 觸發下一層面板的進場演出
            _coroutineService.StartCoroutine(Guard(nextStep.OnRevealed(), $"{nextLabel}.OnRevealed", id));
        }
        finally
        {
            if (id == _runId)
            {
                _isTransitioning = false;
                if (_transitions != null) _transitions.CancelAll();
            }
        }
    }

    private ITransitionPlayer GetCover(IBattleEndStep step)
    {
        if (!step.Slot.HasValue || _transitions == null) return null;
        return _transitions.Get(step.Slot.Value);
    }

    /// <summary>
    /// 逐步執行一段 coroutine：丟例外時記錄並結束它，不往外擴散；流程被取消時也會停下。
    /// 目的：任何一個面板或過場的失敗，都不能讓玩家失去後面的出口（MGF）。
    /// 例外只會在這段的「本體程式碼」被攔到；它 yield 出去的巢狀 coroutine 若出錯，
    /// 只會中止這一段，同樣不影響主流程。
    /// </summary>
    private IEnumerator Guard(IEnumerator routine, string label, int id)
    {
        while (id == _runId)
        {
            object current;
            try
            {
                if (!routine.MoveNext()) yield break;
                current = routine.Current;
            }
            catch (Exception e)
            {
                Debug.LogError($"[BattleEndSequencer] {label} 發生例外，已略過並繼續流程：{e}");
                yield break;
            }
            yield return current;
        }
    }

    private bool SafeShow(IBattleEndStep step, BattleEndContext ctx, string label)
    {
        try
        {
            step.Show(ctx);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[BattleEndSequencer] {label}.Show 發生例外，略過此面板：{e}");
            return false;
        }
    }

    private static void SafeHide(IBattleEndStep step, string label)
    {
        try
        {
            if (IsAlive(step)) step.Hide();
        }
        catch (Exception e)
        {
            Debug.LogError($"[BattleEndSequencer] {label}.Hide 發生例外，已略過：{e}");
        }
    }

    private static bool SafeShouldShow(IBattleEndStep step, BattleEndContext ctx)
    {
        try
        {
            return step.ShouldShow(ctx);
        }
        catch (Exception e)
        {
            Debug.LogError($"[BattleEndSequencer] {step.GetType().Name}.ShouldShow 發生例外，視為不顯示：{e}");
            return false;
        }
    }
    #endregion

    #region Cancel
    /// <summary>
    /// 時光倒流或強制重置時呼叫：中止流程、收起所有已註冊面板、撤掉過場遮罩。
    /// </summary>
    private void Cancel()
    {
        Debug.Log("[BattleEndSequencer] 收到重置，取消結算流程");

        _runId++;
        _running = false;
        _isTransitioning = false;
        _activePlan.Clear();
        _currentIndex = 0;

        foreach (var step in _steps.ToArray())
        {
            if (IsAlive(step)) step.ForceClose();
        }

        if (_transitions != null) _transitions.CancelAll();
    }
    #endregion

    // Presenter 若被銷毀卻沒 Unregister，這裡擋掉，避免對已銷毀的物件呼叫
    private static bool IsAlive(IBattleEndStep step)
    {
        return !(step is UnityEngine.Object obj) || obj != null;
    }
}