using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Zenject;

public enum UIVisibilityHeadupMode
{
    Standard,
    Subtle
}

public class ResourceHeadupPresenter : MonoBehaviour
{
    [Inject] private SignalBus _signalBus;

    [Header("Mouse Wheel")]
    [Tooltip("滾輪變化量的絕對值小於此值時忽略（避免觸控板的微小抖動）")]
    [SerializeField] private float _scrollThreshold = 0.01f;

    private ResourceHeadupView _view;
    private UIVisibilityHeadupMode? _resourceMode = null;
    private UIVisibilityHeadupMode? _questMode = null;
    private UIVisibilityHeadupMode? _statusMode = null;

    private void Awake()
    {
        _view = GetComponent<ResourceHeadupView>();
        if (_view == null)
        {
            Debug.LogError("ResourceHeadupView reference is missing in ResourceHeadupPresenter.");
        }
    }

    private void Start()
    {
        _signalBus.Subscribe<GameStartedSignal>(OnGameStarted);
        SetResourceMode(UIVisibilityHeadupMode.Subtle, true);
        SetQuestMode(UIVisibilityHeadupMode.Subtle, true);
        SetStatusMode(UIVisibilityHeadupMode.Subtle, true);
    }
    private void OnDestroy()
    {
        _signalBus.Unsubscribe<GameStartedSignal>(OnGameStarted);
        _view = null;
    }

    private void Update()
    {
        HandleMouseWheel();
    }

    private void OnEnable()
    {
        // 資源列：移入展開，移出不收起（收起只由滾輪向下觸發）
        _view.OnPointerEntered += HandleResourcePointerEntered;

        // 任務面板：移入展開、移出收起（使用它自己的判定區）
        _view.OnQuestPointerEntered += HandleQuestPointerEntered;
        _view.OnQuestPointerExited += HandleQuestPointerExited;
        _view.OnStatusPointerEntered += HandleStatusPointerEntered;
        _view.OnStatusPointerExited += HandleStatusPointerExited;
    }

    private void OnDisable()
    {
        _view.OnPointerEntered -= HandleResourcePointerEntered;
        _view.OnQuestPointerEntered -= HandleQuestPointerEntered;
        _view.OnQuestPointerExited -= HandleQuestPointerExited;
        _view.OnStatusPointerEntered -= HandleStatusPointerEntered;
        _view.OnStatusPointerExited -= HandleStatusPointerExited;
    }

    private void OnGameStarted()
    {
        SetAllModes(UIVisibilityHeadupMode.Standard);
    }

    #region Pointer Handling
    private void HandleResourcePointerEntered()
    {
        SetResourceMode(UIVisibilityHeadupMode.Standard);
    }

    private void HandleQuestPointerEntered()
    {
        SetQuestMode(UIVisibilityHeadupMode.Standard);
    }

    private void HandleQuestPointerExited()
    {
        SetQuestMode(UIVisibilityHeadupMode.Subtle);
    }

    private void HandleStatusPointerEntered()
    {
        SetStatusMode(UIVisibilityHeadupMode.Standard);
    }
    private void HandleStatusPointerExited()
    {
        SetStatusMode(UIVisibilityHeadupMode.Subtle);
    }
    #endregion

    #region Mouse Wheel Handling
    private void HandleMouseWheel()
    {
        float scrollY = ReadScrollY();
        if (Mathf.Abs(scrollY) < _scrollThreshold) return;

        // 滾輪向下 → 收起；滾輪向上 → 展開
        SetAllModes(scrollY < 0f ? UIVisibilityHeadupMode.Subtle : UIVisibilityHeadupMode.Standard);
    }

    private static float ReadScrollY()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
        return Input.mouseScrollDelta.y;
#endif
    }
    #endregion

    #region Mode Management
    private void SetAllModes(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        SetResourceMode(mode, immediate);
        SetQuestMode(mode, immediate);
        SetStatusMode(mode, immediate);
    }

    private void SetResourceMode(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        if (_resourceMode == mode && !immediate) return;

        _resourceMode = mode;
        _view.TransitionResourcesTo(mode, immediate);
    }

    private void SetQuestMode(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        if (_questMode == mode && !immediate) return;

        _questMode = mode;
        _view.TransitionQuestTo(mode, immediate);
    }

    private void SetStatusMode(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        if(_statusMode == mode && !immediate) return;

        _statusMode = mode;
        _view.TransitionStatusTo(mode, immediate);
    }
    #endregion
}
