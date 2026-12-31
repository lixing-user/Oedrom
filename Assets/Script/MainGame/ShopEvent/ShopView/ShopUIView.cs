using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class ShopUIView : MonoBehaviour
{
    #region Field and Property
    [Header("ShopIcon")]
    [SerializeField] private TextMeshProUGUI CurrentSectionText;

    [Header("BuyWindows")]
    [SerializeField] private PanelView ItemInfoPanel;
    [SerializeField] private ButtonView CloseInfoButton;
    [SerializeField] private ButtonView BuyButton;
    [SerializeField] private TextMeshProUGUI ItemNameText;
    [SerializeField] private TextMeshProUGUI ItemCostText;
    [SerializeField] private Image ItemIconImage;

    [Header("SellWindows")]
    [SerializeField] private PanelView SellObject;
    [SerializeField] private TextMeshProUGUI TotalSellValueText;
    [SerializeField] private ButtonView SellRequestButton;
    [SerializeField] private PanelView SellConfirmPanel;
    [SerializeField] private ButtonView SellButton;
    [SerializeField] private PieceIconListView SellIconList;

    [Header("RepairWindows")]
    [SerializeField] private PanelView RepairObject;
    [SerializeField] private TextMeshProUGUI TotalRepairValueText;
    [SerializeField] private ButtonView RepairRequestButton;
    [SerializeField] private PanelView RepairConfirmPanel;
    [SerializeField] private ButtonView RepairButton;

    [Header("SectionChangeButton")]
    [SerializeField] private ButtonView LChangeSectionButton;
    [SerializeField] private ButtonView RChangeSectionButton;
    [SerializeField] private TextMeshProUGUI LChangeSectionText;
    [SerializeField] private TextMeshProUGUI RChangeSectionText;

    [Header("Loot")]
    [SerializeField] private PanelView LootConfirmPanel;
    [SerializeField] private ButtonView LootConfirmButton;

    [Header("Exit")]
    [SerializeField] private ButtonView ExitShopConfirmButton;
  

    public event System.Action OnConfirmBuyClicked;

    public event System.Action OnRequestSellClicked;
    public event System.Action OnConfirmSellClicked;

    public event System.Action OnRequestedRepairClicked;
    public event System.Action OnConfirmRepairClicked;

    public event System.Action OnSectionChangeLeftRequested;
    public event System.Action OnSectionChangeRightRequested;

    public event System.Action OnLootConfirmed;

    public event System.Action OnExitShopConfirmed;
    public event System.Action OnBackClicked;

    public void SetSellIcons(IReadOnlyList<Sprite> icons) => SellIconList.SetIcons(icons);
    #endregion

    #region Unity Lifecycle
    private readonly List<System.Action> _unbinders = new List<System.Action>();

    private void Bind(ButtonView button, System.Action handler)
    {
        button.OnClicked += handler;
        _unbinders.Add(() => button.OnClicked -= handler);
    }

    private void Bind(PanelView panel, System.Action handler)
    {
        panel.OnBackRequested += handler;
        _unbinders.Add(() => panel.OnBackRequested -= handler);
    }


    void Start()
    {
        Bind(LChangeSectionButton, () => OnSectionChangeLeftRequested?.Invoke());
        Bind(RChangeSectionButton, () => OnSectionChangeRightRequested?.Invoke());

        Bind(BuyButton, () => OnConfirmBuyClicked?.Invoke());
        Bind(CloseInfoButton, () => OnBackClicked?.Invoke());

        Bind(SellRequestButton, () => OnRequestSellClicked?.Invoke());
        Bind(SellButton, () => OnConfirmSellClicked?.Invoke());
        Bind(SellConfirmPanel, () => OnBackClicked?.Invoke());

        Bind(RepairRequestButton, () => OnRequestedRepairClicked?.Invoke());
        Bind(RepairButton, () => OnConfirmRepairClicked?.Invoke());
        Bind(RepairConfirmPanel, () => OnBackClicked?.Invoke());

        Bind(LootConfirmButton, () => OnLootConfirmed?.Invoke());
        Bind(LootConfirmPanel, () => OnBackClicked?.Invoke());

        Bind(ExitShopConfirmButton, () => OnExitShopConfirmed?.Invoke());
    }
    void OnDestroy()
    {
        foreach (var unbind in _unbinders) unbind();
        _unbinders.Clear();
    }
    #endregion

    #region 互動內容

    public void SetCurrentSection(string title)
    {
        if (CurrentSectionText != null) CurrentSectionText.text = title;
    }
    public void SetSectionChangeTexts(string leftTitle, string rightTitle)
    {
        if (LChangeSectionText != null) LChangeSectionText.text = leftTitle;
        if (RChangeSectionText != null) RChangeSectionText.text = rightTitle;
    }

    #region Buy & Loot
    public void ShowItemInfoPanel(ShopItemDisplayData data)
    {
        if (ItemNameText != null) ItemNameText.text = data.DisplayName;
        if (ItemCostText != null) ItemCostText.text = $"{data.Cost} G";
        if (ItemIconImage != null)
        {
            ItemIconImage.sprite = data.Icon;
            ItemIconImage.enabled = data.Icon != null;   // 補給品沒有圖時直接隱藏
        }
        ItemInfoPanel.Show();
    }

    public void HideItemInfoPanel()
    {
        ItemInfoPanel.Hide();
    }

    public void ShowLootPanel()
    {
        LootConfirmPanel.Show();
    }

    public void HideLootPanel()
    {
        LootConfirmPanel.Hide();
    }
    #endregion

    #region Sell
    public void UpdateSellValueText(int totalValue)
    {
        if (TotalSellValueText != null)
            TotalSellValueText.text = $"Total: {totalValue} G";
    }

    public void ShowSellConfirmPanel()
    {
        TotalSellValueText.alpha = 1f; // 確保文字可見
        SellConfirmPanel.Show();
    }

    public void HideSellConfirmPanel()
    {
        TotalSellValueText.alpha = 0f; // 隱藏文字
        SellConfirmPanel.Hide();
    }

    public void ShowSellRequestButton()
    {
        SellObject.Show();
    }
    public void HideSellRequestButton()
    {
        SellObject.Hide();
    }
    #endregion

    #region Repair
    public void ShowRepairRequestButton()
    {
        RepairObject.Show();
    } 
    public void HideRepairRequestButton()
    {
        RepairObject.Hide();
    }

    public void UpdateRepairValueText(int totalValue)
    {
        if (TotalRepairValueText != null)
            TotalRepairValueText.text = $"Total: {totalValue} G";
    }

    public void ShowRepairConfirmPanel()
    {
        TotalRepairValueText.alpha = 1f; // 確保文字可見
        RepairConfirmPanel.Show();
    }
    public void HideRepairConfirmPanel()
    {
        TotalRepairValueText.alpha = 0f; // 隱藏文字
        RepairConfirmPanel.Hide();
    }
    #endregion

    #endregion
}
