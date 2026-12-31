using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using Zenject;

/// <summary>
/// 「現在是不是可以顯示提示」的判斷。獨立成介面,是因為單看 CurrentTurn == White
/// 不夠:Resolution 階段(戰鬥結算、獎勵畫面、將死動畫)也還是白方回合,
/// 那時候跳出提示會很怪。需要排除教學腳本步驟、或「只給新手」的條件時,
/// 擴充這個實作即可(例如搭配 ITutorialProgressService.IsStepCompleted)。
/// </summary>
public interface IHintPhaseProvider
{
    bool CanShowHint { get; }
}

/// <summary>
/// 戰鬥場景（Normal / Final / Chase）用的提示時機判斷。
/// 自動偵測教學執行狀態，並保留 FeatureLock("MoveHint") 手動封印後門。
/// </summary>
public class FlowHintPhaseProvider : IHintPhaseProvider
{
    public const string MoveHintFeatureKey = "MoveHint";

    [Inject] private readonly GameFlowStateMachine _flowMachine;
    [InjectOptional] private readonly TutorialStepRunner _tutorialRunner;
    [InjectOptional] private readonly ITutorialOverrideService _overrideService;

    public bool CanShowHint =>
        _flowMachine != null &&
        _flowMachine.CurrentFlow == GameFlow.PlayerTurn &&
        (_tutorialRunner == null || !_tutorialRunner.IsRunning) &&
        (_overrideService == null || !_overrideService.IsFeatureLocked(MoveHintFeatureKey));
}


/// <summary>
/// 玩家回合閒置一段時間後,請求一次提示並發出 ShowMoveHintSignal。
///  - 任何點擊/觸控/按鍵 → 隱藏提示、重新計時。
///  - 離開玩家輸入階段 → 取消請求、隱藏提示、清空快取。
///  - 每個玩家回合最多計算一次,之後重新閒置只會重新顯示快取的提示。
///  - 用 Time.deltaTime(受 timeScale 影響),暫停選單開著時計時會凍結。
/// 取消只會讓請求「結果作廢」,不會中斷引擎搜尋(見 FairyStockfishManager.Gate)。
/// </summary>
public class HintIdleTrigger : ITickable, IDisposable
{
    private const float IdleSecondsBeforeHint = 8f;

    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IMoveHintService _hintService;
    [Inject] private readonly IHintPhaseProvider _phase;

    private float _idleTime;
    private bool _requesting;
    private bool _noHintThisTurn;
    private bool _hintVisible;
    private MoveHint _cachedHint;
    private CancellationTokenSource _cts;
    private int _epoch; // 每次重置 +1,用來讓進行中的請求辨識自己是否已過期

    public void Tick()
    {
        if (!_phase.CanShowHint)
        {
            ResetAll();
            return;
        }

        if (IsUserInteractingThisFrame())
        {
            _idleTime = 0f;
            _noHintThisTurn = false; // 同回合出牌／反悔後允許重新計算
            HideHint();
            return;
        }

        _idleTime += Time.deltaTime;
        if (_idleTime < IdleSecondsBeforeHint || _hintVisible || _requesting || _noHintThisTurn)
            return;

        // 重新顯示快取前，先確認盤面是否仍與快取一致
        if (_cachedHint != null)
        {
            if (_hintService.IsHintStillValid(_cachedHint))
            {
                ShowHint(_cachedHint);
                return;
            }

            _cachedHint = null;
        }

        _ = RequestAndShowAsync();
    }

    private async Task RequestAndShowAsync()
    {
        _requesting = true;
        int epoch = _epoch;
        var cts = new CancellationTokenSource();
        _cts = cts;

        try
        {
            var hint = await _hintService.RequestHintAsync(cts.Token);

            if (cts.IsCancellationRequested || epoch != _epoch || !_phase.CanShowHint) return;

            if (hint == null)
            {
                _noHintThisTurn = true;
                return;
            }

            _cachedHint = hint;
            ShowHint(hint);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[HintIdleTrigger] 請求提示失敗: {ex.Message}");
            _noHintThisTurn = true;
        }
        finally
        {
            _requesting = false;
        }
    }

    private void ShowHint(MoveHint hint)
    {
        _hintVisible = true;
        _signalBus.Fire(new ShowMoveHintSignal { Hint = hint });
    }

    private void HideHint()
    {
        if (!_hintVisible) return;
        _hintVisible = false;
        _signalBus.Fire(new HideMoveHintSignal());
    }

    private void ResetAll()
    {
        _epoch++;
        if (_cts != null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }
        HideHint();
        _idleTime = 0f;
        _noHintThisTurn = false;
        _cachedHint = null;
    }

    private static bool IsUserInteractingThisFrame()
    {
        var mouse = Mouse.current;
        if (mouse != null &&
            (mouse.leftButton.wasPressedThisFrame ||
             mouse.rightButton.wasPressedThisFrame ||
             mouse.leftButton.isPressed ||
             mouse.rightButton.isPressed))
        {
            return true;
        }

        var touch = Touchscreen.current;
        if (touch != null &&
            (touch.primaryTouch.press.wasPressedThisFrame ||
             touch.primaryTouch.press.isPressed))
        {
            return true;
        }

        var keyboard = Keyboard.current;
        return keyboard != null && keyboard.anyKey.wasPressedThisFrame;
    }

    public void Dispose()
    {
        if (_cts != null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }
    }
}