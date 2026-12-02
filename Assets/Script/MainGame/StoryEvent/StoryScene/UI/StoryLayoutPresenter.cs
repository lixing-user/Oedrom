using System;
using System.Collections;
using UnityEngine;
using Zenject;

public interface IStoryPresenter
{
    void LoadChapter(StoryChapterConfig config);
}


public class StoryLayoutPresenter : MonoBehaviour, IStoryPresenter
{
    [Inject] private SignalBus _signalBus;
    [Inject] private StoryPlayer _player;


    [Header("Playback")]
    [SerializeField] private float autoBaseDelay = 1.5f;      // Auto：每句基本停留秒數
    [SerializeField] private float autoPerCharDelay = 0.06f;  // Auto：每個字再加多少秒
    [SerializeField] private float skipInterval = 0.05f;      // Skip：每句間隔


    private IStoryView _view;
    private StoryInputHandler _inputHandler;
    private StoryRuntimeModel _model;
    private StoryChapterConfig _currentConfig;
    private Coroutine _runRoutine;
    private bool _uiVisible = true;
    private int _loadedRun = -1;


    #region 初始化&綁定
    // 放在 Awake：LoadChapter 可能早於 Start，舊版在 Start 才取 View 會 NRE
    void Awake()
    {
        _view = GetComponent<IStoryView>();
        _inputHandler = GetComponent<StoryInputHandler>();

        _player.AutoBaseDelay = autoBaseDelay;
        _player.AutoPerCharDelay = autoPerCharDelay;
        _player.SkipInterval = skipInterval;

        BindViewEvents();
        BindInputEvents();
        BindPlayerEvents();
    }

    void OnDestroy()
    {
        UnbindViewEvents();
        UnbindInputEvents();
        UnbindPlayerEvents();
        _player.Abort(_loadedRun);
    }

    public void LoadChapter(StoryChapterConfig config)
    {
        _currentConfig = config;

        if (_runRoutine != null) StopCoroutine(_runRoutine);

        _uiVisible = true;
        _view.ToggleUIVisibility(true);
        _view.SetAutoPlayState(false);
        _view.HideLogPanel();
        _view.HideQuitPanel();
        _view.HideSkipWarningPanel();

        _player.Load(config);                       // 重設 Model 與 Stage
        _loadedRun = _player.RunId;
        _runRoutine = StartCoroutine(_player.Run()); // Presenter 只當協程宿主
    }

    private void BindViewEvents()
    {
        _view.OnAutoPlayToggled += OnAutoPlayToggled;
        _view.OnVisibilityToggled += OnVisibilityToggled;
        _view.OnLogShowRequested += OnLogShowRequested;
        _view.OnLogHideRequested += OnLogHideRequested;
        _view.OnSkipRequested += OnSkipDialogueRequested;   // 點按鈕：先跳確認視窗
        _view.OnSkipConfirmed += OnSkipDialogueConfirmed;
        _view.OnSkipCanceled += OnSkipDialogueCanceled;
        _view.OnQuitRequested += OnQuitRequested;
        _view.OnQuitConfirmed += OnQuitConfirmed;
        _view.OnBackClicked += OnBackClicked;
    }

    private void UnbindViewEvents()
    {
        _view.OnAutoPlayToggled -= OnAutoPlayToggled;
        _view.OnVisibilityToggled -= OnVisibilityToggled;
        _view.OnLogShowRequested -= OnLogShowRequested;
        _view.OnLogHideRequested -= OnLogHideRequested;
        _view.OnSkipRequested -= OnSkipDialogueRequested;
        _view.OnSkipConfirmed -= OnSkipDialogueConfirmed;
        _view.OnSkipCanceled -= OnSkipDialogueCanceled;
        _view.OnQuitRequested -= OnQuitRequested;
        _view.OnQuitConfirmed -= OnQuitConfirmed;
        _view.OnBackClicked -= OnBackClicked;
    }

    private void BindInputEvents()
    {
        _inputHandler.OnAdvanceRequested += OnAdvanceRequested;
        _inputHandler.OnSkipStarted += OnFastForwardStarted;   // 按住 Ctrl：快速閱讀
        _inputHandler.OnSkipEnded += OnFastForwardEnded;
    }

    private void UnbindInputEvents()
    {
        _inputHandler.OnAdvanceRequested -= OnAdvanceRequested;
        _inputHandler.OnSkipStarted -= OnFastForwardStarted;
        _inputHandler.OnSkipEnded -= OnFastForwardEnded;
    }

    private void BindPlayerEvents()
    {
        _player.Finished += OnPlayerFinished;
        _player.AutoChanged += OnPlayerAutoChanged;
    }

    private void UnbindPlayerEvents()
    {
        _player.Finished -= OnPlayerFinished;
        _player.AutoChanged -= OnPlayerAutoChanged;
    }
    #endregion

    #region Input / View Event 處理
    private void OnAdvanceRequested()
    {
        // UI 被隱藏時，第一下點擊只負責把 UI 叫回來
        if (!_uiVisible)
        {
            _uiVisible = true;
            _view.ToggleUIVisibility(true);
            return;
        }

        _player.RequestAdvance();
    }

    private void OnVisibilityToggled()
    {
        _uiVisible = !_uiVisible;
        _view.ToggleUIVisibility(_uiVisible);
    }

    private void OnAutoPlayToggled(bool isOn) => _player.SetAuto(isOn);
    private void OnFastForwardStarted() => _player.SetSkipping(true);
    private void OnFastForwardEnded() => _player.SetSkipping(false);

    private void OnLogShowRequested()
    {
        _player.SetPaused(true);
        _view.ShowLogPanel(_player.History);
    }

    private void OnLogHideRequested()
    {
        _view.HideLogPanel();
        _player.SetPaused(false);
    }

    private void OnSkipDialogueRequested()
    {
        _player.SetPaused(true);
        _view.ShowSkipWarningPanel();
    }

    private void OnSkipDialogueConfirmed()
    {
        _view.HideSkipWarningPanel();
        _player.Finish();   // 走一般結束流程，只會通知一次
    }

    private void OnSkipDialogueCanceled()
    {
        _view.HideSkipWarningPanel();
        _player.SetPaused(false);
    }

    private void OnQuitRequested()
    {
        _player.SetPaused(true);
        _view.ShowQuitPanel();
    }

    private void OnQuitConfirmed()
    {
        _player.Abort();
        _signalBus.Fire(new RequestSessionStateChangeSignal
        {
            TargetState = GameSessionState.MainMenu
        });
    }

    private void OnBackClicked()
    {
        _view.HideLogPanel();
        _view.HideQuitPanel();
        _view.HideSkipWarningPanel();
        _player.SetPaused(false);
    }
    #endregion

    #region Player Event 處理
    private void OnPlayerAutoChanged(bool isOn) => _view.SetAutoPlayState(isOn);   // WithoutNotify，不會回圈

    private void OnPlayerFinished()
    {
        _signalBus.Fire(new DialogueEndedSignal
        {
            ChapterId = _currentConfig.chapterId,
            IsLastChapter = _currentConfig.nextChapter == null
        });
    }
    #endregion
}