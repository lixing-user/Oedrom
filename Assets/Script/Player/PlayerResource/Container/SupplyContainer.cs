using TMPro;
using UnityEngine;

public class SupplyContainer : ResourceContainerBase
{
    [Header("Supply 專屬")]
    //[Tooltip("留空 = 退回純 Image.fillAmount（無殘影與回饋）")]
    //[SerializeField] private AnimatedFillBar _animatedBar;
    [Tooltip("留空 = 不顯示數字。若同物件掛有 CountUpText 會自動啟用滾動數字")]
    [SerializeField] private TMP_Text _valueText;

    private CountUpText _countUp;

    protected override VariableType ResourceType => VariableType.supply;
    protected override float MaxValue => _resourceManager.GetMaxValue(ResourceType);
    protected override bool UseSegmentedShader => false;      // 不使用分格材質
    protected override float QuantizeFill(float pct) => pct;  // 連續填充

    protected override void Awake()
    {
        // 前景條只需要在 AnimatedFillBar 指派一次
        //if (_animatedBar != null && _resourceBar == null)
        //    _resourceBar = _animatedBar.Front;

        if (_valueText != null)
            _countUp = _valueText.GetComponent<CountUpText>();

        base.Awake();
    }

    protected override void OnValueUpdated(float currentValue, bool instant)
    {
        if (_valueText == null) return;

        if (_countUp != null)
            _countUp.SetValue(currentValue, instant);
        else
            _valueText.text = Mathf.FloorToInt(currentValue).ToString();
    }
}