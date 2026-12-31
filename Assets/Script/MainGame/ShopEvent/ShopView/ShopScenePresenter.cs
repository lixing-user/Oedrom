using ChessPieceCardProduction;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public struct ShopItemDisplayData
{
    public string ItemId;
    public ShopItemType ItemType;      // 讓 Spawner 知道這是棋子還是補給品
    public ChessPieceType? PieceType;
    public string DisplayName;
    public int Cost;
    public Sprite Icon;
}

public class ShopScenePresenter : MonoBehaviour
{
    [Inject] private SignalBus _signalBus;
    [Inject] private IShopService _shopService;
    [Inject] private IHandUIStateManager _handUIManager;
    [Inject] private IPieceIconResolver _iconResolver;

    private ShopUIView _view;
    private Shop3DView _view3D;
    private ShopCameraControler _cameraView; 
    private int _currentSectionIndex = 0;
    private const int SectionCount = 3;
    private bool _isBound;

    private CardID _pendingLootCardId = CardID.Empty;
    private string _selectedItemId;

    private readonly Dictionary<string, ShopItemDisplayData> _displayCache = new();

    private readonly List<Sprite> _pendingSellIcons = new();
    private List<CardID> _pendingSellCardIds = new List<CardID>();
    private int _accumulatedSellValue = 0;

    private List<CardID> _pendingRepairCardIds = new List<CardID>();
    private int _accumulatedRepairValue = 0;

    #region Initialize
    public void InitializeView()
    {
        _view = GetComponent<ShopUIView>();
        _view3D = GetComponent<Shop3DView>();
        _cameraView = GetComponent<ShopCameraControler>();

        _handUIManager.RefreshAllCards();
        BindViewEvents();

        if (_shopService.IsShopLooted())
        {
            SetupLootedShopView();
        }
        else
        {
            InitializeShopItems(); // 正常的生成商品
        }

        _view.HideSellRequestButton();  
        _view.HideRepairRequestButton();
        HandleCloseAllPanel(); // 確保一開始所有面板都是關閉的
        RefreshSectionTexts();
    }
    void OnDestroy()
    {
        UnbindViewEvent();
    }

    private void BindViewEvents()
    {
        if (_isBound) return;      // 重複初始化不會重複訂閱
        _isBound = true;

        _view.OnSectionChangeLeftRequested += HandleSectionChangeLeft;
        _view.OnSectionChangeRightRequested += HandleSectionChangeRight;
        _view.OnConfirmBuyClicked += HandleBuyItemConfirmed;
        _view.OnRequestSellClicked += HandleSellItemRequested;
        _view.OnConfirmSellClicked += HandleSellItemConfirmed;
        _view.OnRequestedRepairClicked += HandleRepairItemRequested;
        _view.OnConfirmRepairClicked += HandleRepairItemConfirmed;
        _view.OnLootConfirmed += HandleLootConfirmed;
        _view.OnBackClicked += HandleCloseAllPanel;
        _view.OnExitShopConfirmed += HandleShopExit;
        _cameraView.OnSectionArrived += HandleSectionArrived;

        _signalBus.Subscribe<ShopItemClickedSignal>(OnShopItemClicked);
        _signalBus.Subscribe<RequestSectionChangeSignal>(OnSectionChangeRequested);
        _signalBus.Subscribe<RequestLootBattleSignal>(OnLootConfirmRequested);
        _signalBus.Subscribe<RequestAddSellItemSignal>(OnAddSellItemRequested);
        _signalBus.Subscribe<RequestAddRepairItemSignal>(OnAddRepairItemRequested);
        _signalBus.Subscribe<ShopCardDragSignal>(OnCardDragChanged);
    }
    private void UnbindViewEvent()
    {
        if (!_isBound) return;     // 沒初始化過就不解除
        _isBound = false;

        _view.OnSectionChangeLeftRequested -= HandleSectionChangeLeft;
        _view.OnSectionChangeRightRequested -= HandleSectionChangeRight;
        _view.OnConfirmBuyClicked -= HandleBuyItemConfirmed;
        _view.OnRequestSellClicked -= HandleSellItemRequested;
        _view.OnConfirmSellClicked -= HandleSellItemConfirmed;
        _view.OnRequestedRepairClicked -= HandleRepairItemRequested;
        _view.OnConfirmRepairClicked -= HandleRepairItemConfirmed;
        _view.OnLootConfirmed -= HandleLootConfirmed;
        _view.OnBackClicked -= HandleCloseAllPanel;
        _view.OnExitShopConfirmed -= HandleShopExit;
        _cameraView.OnSectionArrived -= HandleSectionArrived;

        _signalBus.TryUnsubscribe<ShopItemClickedSignal>(OnShopItemClicked);
        _signalBus.TryUnsubscribe<RequestSectionChangeSignal>(OnSectionChangeRequested);
        _signalBus.TryUnsubscribe<RequestLootBattleSignal>(OnLootConfirmRequested);
        _signalBus.TryUnsubscribe<RequestAddSellItemSignal>(OnAddSellItemRequested);
        _signalBus.TryUnsubscribe<RequestAddRepairItemSignal>(OnAddRepairItemRequested);
        _signalBus.TryUnsubscribe<ShopCardDragSignal>(OnCardDragChanged);
    }


    private void InitializeShopItems()
    {
        var displayDataList = new List<ShopItemDisplayData>();

        foreach (var item in _shopService.GetAvailableShopItems())
        {
            var d = new ShopItemDisplayData
            {
                ItemId = item.Id,
                ItemType = item.ItemType,
                PieceType = item.PieceType,
                DisplayName = item.PieceType.ToString(),
                Cost = item.Cost,
                Icon = item.PieceType.HasValue ? _iconResolver.GetIcon(item.PieceType.Value) : null
            };
            displayDataList.Add(d);
            _displayCache[d.ItemId] = d;
        }
        // 4. 把組裝好的資料丟給 View 顯示
        _view3D.Spawn3DItems(displayDataList);
    }

    private void SetupLootedShopView()
    {
        Debug.Log("[ShopPresenter] 這間店已經被搶過了！");
    }

    private static string GetSectionTitle(ShopSection section) => section switch
    {
        ShopSection.Buy => "買入",
        ShopSection.Sell => "賣出",
        ShopSection.Repair => "修復",
        _ => section.ToString()
    };
    #endregion

    #region 購買邏輯
    private void OnShopItemClicked(ShopItemClickedSignal signal)
    {
        if (!_displayCache.TryGetValue(signal.ItemId, out var data)) return;
        _selectedItemId = signal.ItemId;
        _view.ShowItemInfoPanel(data);
        Debug.Log($"點擊了商品: {signal.ItemId}");
    }

    private void HandleBuyItemConfirmed()
    {
        if (string.IsNullOrEmpty(_selectedItemId)) return;

        bool isSuccess = _shopService.TryBuyItem(_selectedItemId);

        if (isSuccess)
        {
            Debug.Log($"購買成功: {_selectedItemId}");
            _view.HideItemInfoPanel();
            _displayCache.Remove(_selectedItemId);
            _view3D.Remove3DItem(_selectedItemId);
            _selectedItemId = null; // 清除選取狀態
        }
        else
        {
            Debug.Log("購買失敗 (餘額不足或商品已不存在)");
            // 可以在此發送信號或呼叫 View 顯示錯誤提示
        }
    }
    #endregion

    #region 賣出邏輯
    private void OnAddSellItemRequested(RequestAddSellItemSignal signal)
    {
        // 避免重複加入同一張卡
        if (_pendingSellCardIds.Contains(signal.CardId)) return;

        // 1. 記錄狀態
        _pendingSellCardIds.Add(signal.CardId);
        _pendingSellIcons.Add(_iconResolver.GetIcon(signal.PieceType));

        // 2. 計算並累加金額
        int value = _shopService.GetCardSellValue(signal.CardId);
        _accumulatedSellValue += value;

        // 3. 更新 3D 畫面 (隨機放置)
        _view3D.SpawnPendingSellItem(signal.PieceType);

        // 4. 更新 UI 畫面
        _view.UpdateSellValueText(_accumulatedSellValue);
        _view.ShowSellRequestButton();
        _view.SetSellIcons(_pendingSellIcons);

        Debug.Log($"[ShopPresenter] 準備賣出 {signal.CardId}, 目前累積金額: {_accumulatedSellValue}");
    }

    private void HandleSellItemRequested()
    {
        _view.ShowSellConfirmPanel();
    }

    private void HandleSellItemConfirmed()
    {
        if (_pendingSellCardIds.Count == 0) return;

        bool isSuccess = _shopService.TrySellCards(_pendingSellCardIds);

        if (isSuccess)
        {
            // 清理暫存狀態
            ClearPendingSellState();
        }
        else
        {
            Debug.LogWarning("[ShopPresenter] 批次賣出失敗！");
        }

        _view.HideSellRequestButton();
    }

    private void ClearPendingSellState()
    {
        _pendingSellCardIds.Clear();
        _accumulatedSellValue = 0;
        _view3D.ClearPendingSellItems();
        _pendingSellIcons.Clear();                                        
        _view.SetSellIcons(_pendingSellIcons);
        _view.HideSellConfirmPanel();
    }

    #region 修復邏輯
    private void OnAddRepairItemRequested(RequestAddRepairItemSignal signal)
    {
        // 避免重複加入同一張卡
        if (_pendingRepairCardIds.Contains(signal.CardId)) return;

        // 1. 記錄狀態
        _pendingRepairCardIds.Add(signal.CardId);

        // 2. 計算並累加金額
        int value = _shopService.GetCardRepairCost(signal.CardId);
        _accumulatedRepairValue += value;

        // 3. 更新 3D 畫面 (隨機放置)
        _view3D.SpawnPendingRepairItem(signal.PieceType);

        // 4. 更新 UI 畫面
        _view.UpdateRepairValueText(_accumulatedRepairValue);
        _view.ShowRepairRequestButton();
        Debug.Log($"[ShopPresenter] 準備修復 {signal.CardId}, 目前累積修復費用: {_accumulatedRepairValue}");
    }

    private void HandleRepairItemRequested()
    {
        _view.ShowRepairConfirmPanel();
    }

    private void HandleRepairItemConfirmed()
    {
        if (_pendingRepairCardIds.Count == 0) return;

        bool isSuccess = _shopService.TryRepairCard(_pendingRepairCardIds);

        if (isSuccess)
        {
            // 清理暫存狀態
            ClearPendingRepairState();
        }
        else
        {
            Debug.LogWarning("[ShopPresenter] 批次修復失敗！");
        }

        _view.HideRepairRequestButton();
    }

    private void ClearPendingRepairState()
    {
        _pendingRepairCardIds.Clear();
        _accumulatedRepairValue = 0;
        _view3D.ClearPendingRepairItems();
        _view.HideRepairConfirmPanel();
    }
    #endregion

    #endregion

    #region 切換區域
    private void HandleSectionArrived(ShopSection section)
    {
        RestoreSectionUI(section);
        _signalBus.Fire(new ShopSectionChangedSignal { CurrentSection = section });
    }

    private void OnSectionChangeRequested(RequestSectionChangeSignal signal)
    {
        ChangeSection(signal.Direction);
    }
    private void ChangeSection(int direction)
    {
        // 循環演算法： (當前 + 位移 + 總數) % 總數
        _currentSectionIndex = (_currentSectionIndex + direction + SectionCount) % SectionCount;
        ShopSection targetSection = (ShopSection)_currentSectionIndex;

        SuspendSectionUI();
        RefreshSectionTexts();
        _cameraView.MoveToSection(targetSection);

        Debug.Log($"目前商店區域：{targetSection}");
    }

    private void RefreshSectionTexts()
    {
        ShopSection current = (ShopSection)_currentSectionIndex;
        ShopSection left = (ShopSection)((_currentSectionIndex - 1 + SectionCount) % SectionCount);
        ShopSection right = (ShopSection)((_currentSectionIndex + 1) % SectionCount);

        _view.SetCurrentSection(GetSectionTitle(current));
        _view.SetSectionChangeTexts(GetSectionTitle(left), GetSectionTitle(right));
    }

    private void HandleSectionChangeLeft()
    {
        ChangeSection(-1);
    }

    private void HandleSectionChangeRight()
    {
        ChangeSection(1);
    }

    private void SuspendSectionUI()
    {
        HandleCloseAllPanel();              // ItemInfo / Loot / Confirm 面板，順便清 _selectedItemId
        _view.HideSellRequestButton();
        _view.HideRepairRequestButton();
    }

    private void RestoreSectionUI(ShopSection section)
    {
        if (section == ShopSection.Sell && _pendingSellCardIds.Count > 0)
        {
            _view.UpdateSellValueText(_accumulatedSellValue);
            _view.ShowSellRequestButton();      // 只恢復請求按鈕，不自動彈出確認面板
        }
        else if (section == ShopSection.Repair && _pendingRepairCardIds.Count > 0)
        {
            _view.UpdateRepairValueText(_accumulatedRepairValue);
            _view.ShowRepairRequestButton();
        }
    }
    #endregion

    #region 搶劫戰鬥邏輯
    private void OnLootConfirmRequested(RequestLootBattleSignal signal)
    {
        if (_shopService.IsShopLooted())
        {
            Debug.LogWarning("[ShopPresenter] 商店已經被洗劫一空，無法再次搶劫！");
            return;
        }

        _pendingLootCardId = signal.CardId;
        _view.ShowLootPanel();
    }

    private void HandleLootConfirmed()
    {
        if (_pendingLootCardId != CardID.Empty)
        {
            _shopService.TryTriggerLootBattle(_pendingLootCardId);
        }

        // 關閉 UI 並清除狀態
        _pendingLootCardId = CardID.Empty;
        _view.HideLootPanel();
    }

    private void HandleLootCanceled()
    {
        _pendingLootCardId = CardID.Empty;
        _view.HideLootPanel();
    }
    #endregion

    #region 離開商店
    private void HandleShopExit()
    {
        Debug.Log("[ShopPresenter] 玩家選擇離開商店");

        _shopService.ClearShopState();

        _signalBus.Fire(new RequestSessionStateChangeSignal
        {
            TargetState = GameSessionState.MainGame
        });
        //_signalBus.Fire(new SceneReactivatedSignal("Shop"));
    }
    #endregion

    #region 高光顯示放置區域
    private void OnCardDragChanged(ShopCardDragSignal s)
    {
        if (!s.IsDragging) { _view3D.HideDropZones(); return; }

        _view3D.ShowDropZones(battleAvailable: !_shopService.IsShopLooted());  // 業務判斷留在 Presenter
        _view3D.SetHoveredZone(s.HoveredZone);
    }
    #endregion

    private void HandleCloseAllPanel()
    {
        _selectedItemId = null;
        _view.HideLootPanel();
        _view.HideSellConfirmPanel();
        _view.HideItemInfoPanel();
        _view.HideRepairConfirmPanel();
    }
}

#region Signals
public class RequestSectionChangeSignal
{
    public int Direction; // 1 為右, -1 為左
}

public class ShopSectionChangedSignal
{
    public ShopSection CurrentSection;
}
#endregion