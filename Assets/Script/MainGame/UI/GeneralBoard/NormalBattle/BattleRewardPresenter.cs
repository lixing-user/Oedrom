using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

public class BattleRewardPresenter : MonoBehaviour, IBattleEndStep
{
    [Inject] private BattleEndSequencer _sequencer;
    [Inject] private IResourceManager _resourceManager;
    [Inject] private IRewardService _rewardService;
    [Inject] private IPieceIconResolver _iconResolver;

    private BattleRewardView _view;
    private List<PieceID> _selectedIds = new List<PieceID>();
    private int _maxSelectable; // 本次最多可選取的數量

    private ResourceRewardData _currentResourceData;
    // Show 時記下領取前的數值，供 OnRevealed 的填條動畫使用
    private float _oldMorale;
    private float _oldSupply;

    // 玩家是否已按下「確認領取」
    private bool _claimed;

    void Start()
    {
        _view = GetComponent<BattleRewardView>();
        _sequencer.Register(this);

        _view.OnSlotToggled += OnSlotToggled;
        _view.OnConfirmClicked += OnConfirmCollect;
    }
    void OnDestroy()
    {
        _sequencer.Unregister(this);

        _view.OnSlotToggled -= OnSlotToggled;
        _view.OnConfirmClicked -= OnConfirmCollect;
    }

    #region 核心功能

    #region IBattleEndStep
    public int Order => BattleEndOrder.Reward;
    public TransitionSlot? Slot => TransitionSlot.BeforeReward;

    public bool ShouldShow(BattleEndContext ctx) => ctx.IsRewardEligible;

    // 原本 OnShowRewardRequested 的內容。只在過場遮住畫面時呼叫
    public void Show(BattleEndContext ctx)
    {
        _claimed = false;
        _selectedIds.Clear();

        // 1. 卡牌獎勵：Domain → UI DTO，只在這裡做一次
        var uiData = _rewardService.GetAvailableRewards()
            .Select(piece => new RewardUIData
            {
                Id = piece.Id,
                Type = piece.Type,
                DisplayName = piece.Type.ToString(),
                Icon = _iconResolver.GetIcon(piece.Type),
                IsBroken = piece.IsBroken,
                SupplyCost = 0
            })
            .ToList();

        _view.SetupRewardOptions(uiData);
        _maxSelectable = _rewardService.GetMaxSelectableCount(uiData.Count);
        RefreshSelectionState();

        // 2. 處理基礎資源獎勵
        _currentResourceData = _rewardService.GenerateResourceRewards();

        // 取得當前資源狀態
        _oldMorale = _resourceManager.GetVariable(VariableType.morale);
        float maxMorale = _resourceManager.GetMaxValue(VariableType.morale);
        _oldSupply = _resourceManager.GetVariable(VariableType.supply);
        float maxSupply = _resourceManager.GetMaxValue(VariableType.supply);

        // 設定 View 的初值與預覽值
        _view.SetupMoraleDisplay(_oldMorale, _currentResourceData.MoraleAmount, maxMorale);
        _view.SetSupplyDisplay(_oldSupply, _currentResourceData.SupplyAmount, maxSupply);
        _view.SetupCoinRewards(_currentResourceData);

        // 3. 顯示面板
        _view.ShowRewardPanel();

        if (uiData.Count == 0)
        {
            Debug.Log("[BattleReward] 卡牌獎勵庫為空，僅派發資源獎勵");
        }
    }

    // 過場撤除後才開始資源發放與填條動畫，否則動畫會在遮罩還沒撤完時就播完
    public IEnumerator OnRevealed() => CollectResourcesCoroutine(_oldMorale, _oldSupply);

    public void Hide()
    {
        _selectedIds.Clear();
        _view.HideRewardPanel();
    }

    public void ForceClose() => Hide();
    #endregion

    private void RefreshSelectionState() => _view.UpdateSelectionState(_selectedIds.Count, _maxSelectable);

    private void OnSlotToggled(PieceID id, bool isSelected)
    {
        if (_claimed) return; // 確認領取後不再變動選取狀態與計數

        if (isSelected)
        {
            if (!_selectedIds.Contains(id)) _selectedIds.Add(id);
        }
        else
        {
            _selectedIds.Remove(id);
        }

        RefreshSelectionState();
    }

    // 當玩家點擊 UI 上的「確認領取」大按鈕時
    public void OnConfirmCollect()
    {
        if (_claimed) return;
        _claimed = true;

        if (_selectedIds.Count > 0)
        {
            foreach (var id in _selectedIds)
            {
                _rewardService.ClaimCardReward(id);
            }
        }

        _selectedIds.Clear();
        Debug.Log("[BattleReward] 獎勵結算完成，通知 Sequencer 關閉面板");

        // 不再自己隱藏，交由 Sequencer 播下一層過場並在遮住時收起
        _sequencer.RequestClose(this);
    }

    private IEnumerator CollectResourcesCoroutine(float oldMorale, float oldSupply)
    {
        yield return new WaitForSeconds(0.5f);

        _rewardService.ClaimResourceRewards();

        Sequence animSequence = DOTween.Sequence();

        if (_currentResourceData.MoraleAmount > 0)
        {
            float maxMorale = _resourceManager.GetMaxValue(VariableType.morale);
            animSequence.Join(_view.PlayMoraleFillAnimation(oldMorale, oldMorale + _currentResourceData.MoraleAmount, maxMorale));
        }

        if (_currentResourceData.SupplyAmount > 0)
        {
            float maxSupply = _resourceManager.GetMaxValue(VariableType.supply);
            animSequence.Join(_view.PlaySupplyFillAnimation(oldSupply, oldSupply + _currentResourceData.SupplyAmount, maxSupply));
        }

        // 等待動畫序列播放完畢 (此時玩家可能正在思考要選哪張卡)
        if (animSequence.Duration() > 0)
        {
            yield return animSequence.WaitForCompletion();
        }
    }
    #endregion
}