using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public interface IFlowPresentation
{
    Task WaitUntilBannersIdleAsync();
}

public class GameFlowViewS : MonoBehaviour, IFlowPresentation, IFlowBannerEvents
{
    #region Properties
    [Header("Flow State Display")]
    [SerializeField] private TextMeshProUGUI _flowStateText;
    [SerializeField] private Image _flowStateIcon;
    [SerializeField] private Color _playerTurnColor = Color.blue;
    [SerializeField] private Color _enemyTurnColor = Color.red;


    [Header("Transition Popup")]
    [SerializeField] private SlidePopup _transitionPopup;


    [Header("GameEnd Popup")]
    [SerializeField] private GameObject _endGndPopup;
    [SerializeField] private CanvasGroup _endTransitionCanvasGroup;
    [SerializeField] private float _endPopupDuration = 4f;

    private readonly Queue<(string message, FlowTransitionType type)> _turnQueue = new();
    private bool _isPlayingBanner;

    public event Action<FlowTransitionType> OnBannerPlayed;
    // 給外部 await「所有 banner 播完」用
    private TaskCompletionSource<bool> _idleSource;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        if (_transitionPopup == null)
        {
            Debug.LogError("[GameFlowViewS] 請在 Inspector 指定 _transitionPopup。", this);
            return;
        }

        _transitionPopup.Stop();
    }

    private void OnDestroy()
    {
        // 場景卸載時 popup 的 tween 會被 SetLink 殺掉，onFinished 不會被呼叫，
        // 這裡主動放行等待中的 await，避免狀態機永遠卡住。
        _turnQueue.Clear();
        _isPlayingBanner = false;
        CompleteIdle();
    }
    #endregion

    #region Public Methods (由 Presenter 調用)

    #region 測試用
    /// <summary>
    /// 更新回合狀態顯示
    /// </summary>
    public void UpdateTurnState(Team team, string displayText)
    {
        if (_flowStateText != null)
        {
            _flowStateText.text = displayText;
            _flowStateText.color = team == Team.White ? _playerTurnColor : _enemyTurnColor;

            // 動畫：文字放大效果
            //_flowStateText.transform.DOPunchScale(Vector3.one * 0.2f, 0.5f);
        }

        if (_flowStateIcon != null)
        {
            _flowStateIcon.color = team == Team.White ? _playerTurnColor : _enemyTurnColor;
        }
    }
    public void UpdateFlowState(GameFlow flow, string displayText)
    {
        if (_flowStateText != null)
        {
            _flowStateText.text = displayText;

            // 動畫：文字滑入
            //_phaseStateText.transform.DOLocalMoveX(0, 0.3f).SetEase(Ease.OutBack);
        }
    }
    #endregion

    /// <summary>
    /// 顯示轉換提示彈窗
    /// </summary>
    public void ShowTransitionPopup(string message, FlowTransitionType type)
    {
        if (_transitionPopup == null) return;

        _turnQueue.Enqueue((message, type));
        if (!_isPlayingBanner) PlayNextBanner();
    }

    /// <summary>
    /// 等到佇列內所有 banner 都播完。沒有 banner 在播時會立刻完成。
    /// 給狀態機使用，例如 EnemyTurnStateS 進入後先 await 這個，再讓 AI 走棋。
    /// </summary>
    public Task WaitUntilBannersIdleAsync()
    {
        if (!_isPlayingBanner && _turnQueue.Count == 0)
            return Task.CompletedTask;

        if (_idleSource == null)
        {
            // RunContinuationsAsynchronously：避免 await 後的程式碼
            // 在 DOTween 的 OnComplete 裡同步執行（ChangeState 重入）
            _idleSource = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
        }

        return _idleSource.Task;
    }
    #endregion

    #region Private Methods
    private void PlayNextBanner()
    {
        if (_turnQueue.Count == 0)
        {
            _isPlayingBanner = false;
            CompleteIdle();
            return;
        }

        var (message, type) = _turnQueue.Dequeue();
        _isPlayingBanner = true;
        OnBannerPlayed?.Invoke(type);
        _transitionPopup.Play(message, PlayNextBanner);
    }

    private void CompleteIdle()
    {
        var source = _idleSource;
        _idleSource = null;
        source?.TrySetResult(true);
    }
    #endregion
}
