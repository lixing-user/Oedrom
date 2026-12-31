using UnityEngine;
using Zenject;

public class HoverTooltipPresenter : MonoBehaviour
{
    [Header("3D 資源目標（場景中的四個資源物件）")]
    [SerializeField] private ResourceHoverTarget[] _resourceTargets;


    [Inject] private IResourceManager _resources;
    [Inject] private SignalBus _signalBus;

    // 拖曳中要隱藏 Tooltip；各場景有綁哪個就用哪個，沒綁的就是 null
    [InjectOptional] private ICardInputManager _cardInput;
    [InjectOptional] private IBoardInputHandler _boardInput;

    private static readonly VariableType[] DisplayedTypes =
    {
        VariableType.morale,
        VariableType.popularity,
        VariableType.supply,
        VariableType.coin,
    };

    private HoverTooltipView _view;

    #region Unity Lifecycle
    private void Awake()
    {
        _view = GetComponent<HoverTooltipView>();
        if (_view == null)
        {
            Debug.LogError("[HoverTooltipPresenter] 同一個物件上找不到 HoverTooltipView，已停用", this);
            enabled = false;
        }
    }

    // 與 ResourceContainerBase 相同：OnEnable 先推一次現值，再訂閱變動
    private void OnEnable()
    {
        foreach (var type in DisplayedTypes) Push(type);
        _signalBus.Subscribe<ResourceChangedSignal>(OnResourceChanged);
    }

    private void OnDisable()
    {
        _signalBus.TryUnsubscribe<ResourceChangedSignal>(OnResourceChanged);
    }

    private void Update()
    {
        bool dragging =
            (_cardInput != null && _cardInput.HasActiveCardInput) ||
            (_boardInput != null && _boardInput.HasActiveBoardInput);

        _view.SetSuppressed(dragging);
    }
    #endregion

    #region Resource
    private void OnResourceChanged(ResourceChangedSignal signal)
    {
        Push(signal.Type);
    }

    /// <summary>
    /// 重新向 service 取值而不用 signal.Value：
    /// DispatchDomainEvents 是批次送出，重新取值永遠是最終值。
    /// </summary>
    private void Push(VariableType type)
    {
        if (_resourceTargets == null) return;

        float current = _resources.GetVariable(type);
        float max = _resources.GetMaxValue(type);

        foreach (var target in _resourceTargets)
        {
            if (target != null && target.Type == type)
            {
                target.SetValue(current, max);
            }
        }
    }
    #endregion
}
