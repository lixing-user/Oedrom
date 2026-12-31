using System;
using System.Collections;
using UnityEngine;
using Zenject;

public class BoardGPresenter : MonoBehaviour, IBattleEndStep
{
    [Inject] private BattleEndSequencer _sequencer;

    private IBoardGView _view;


    #region 初始化
    void Start()
    {
        _view = GetComponent<IBoardGView>();

        BindViewEvents();
        _sequencer.Register(this);
    }
    void OnDestroy()
    {
        _sequencer.Unregister(this);
        _view.HideEndScreens();
        UnbindViewEvents();
    }

    private void BindViewEvents()
    {
        _view.OnCloseResultConfirmed += OnCloseResultButtonClicked;
        _view.OnBackClicked += OnBackClicked;
    }
    private void UnbindViewEvents()
    {
        _view.OnCloseResultConfirmed -= OnCloseResultButtonClicked;
        _view.OnBackClicked -= OnBackClicked;
    }
    #endregion

    #region IBattleEndStep
    public int Order => BattleEndOrder.Result;
    public TransitionSlot? Slot => TransitionSlot.BeforeResult;

    // 勝利與失敗都要顯示結算畫面。教學鎖定已由 Gatekeeper 處理，這裡不再檢查
    public bool ShouldShow(BattleEndContext ctx) => true;

    public void Show(BattleEndContext ctx)
    {
        _view.ShowEndBattleUI();

        Debug.Log($"Winner Team : {ctx.Winner}");
        if (ctx.Winner == Team.White)
            ShowVictoryScreen();
        else
            ShowDefeatScreen();
    }

    public IEnumerator OnRevealed() { yield break; }

    public void Hide()
    {
        _view.HideEndBattleUI();
        _view.HideEndScreens();
    }

    public void ForceClose() => Hide();
    #endregion

    #region 效果實作
    private void OnCloseResultButtonClicked()
    {
        _sequencer.RequestClose(this);
    }

    private void OnBackClicked()
    {
        _view?.HideEndScreens();
    }

    private void ShowVictoryScreen()
    {
        Debug.Log("Show Victory Scene");
        _view.ShowVictoryScreen();
    }

    private void ShowDefeatScreen()
    {
        Debug.Log("Show Defeated Scene");
        _view.ShowDefeatScreen();
    }
    #endregion
}
