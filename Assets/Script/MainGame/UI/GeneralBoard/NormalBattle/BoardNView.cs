using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using Zenject;

public class BoardNView : MonoBehaviour, IBoardNView
{
    [Header("Setup")]
    [SerializeField] private PanelView setupPanel;
    [SerializeField] private PanelView startGamePanel;
    [SerializeField] public ButtonView autoArrangeButton;
    [SerializeField] public ButtonView resetButton;
    [SerializeField] public ButtonView startGameButton;

    [Header("Resolution")]
    [SerializeField] private PanelView MGFSceneTransitionPanel;
    [SerializeField] private ButtonView backMGFButton;

    [SerializeField] private PanelView CBSSceneTransitionPanel;
    [SerializeField] private ButtonView engageCBButton;

    [Header("Deployment Info")]
    [SerializeField] private TMP_Text deploymentCountText;

    [Header("Undo")]
    [SerializeField] private ButtonView undoButton;

    public event System.Action OnArrangeRequest;
    public event System.Action OnResetRequest;
    public event System.Action OnStartGameClicked;
    public event System.Action OnBackMainGameRequest;
    public event System.Action OnChaseBattleRequest;
    public event System.Action OnBackClicked;
    public event System.Action OnCBSBackClicked;
    public event System.Action OnUndoClicked;

    #region 初始化&綁定
    void Start()
    {
        if (undoButton != null)
            undoButton.SetInteractable(false);

       BindEvent();
    }

    void OnDestroy()
    {
        UnbindEvent();
    }

    private void BindEvent()
    {
        autoArrangeButton.OnClicked += HandleAutoArrangeClick;
        resetButton.OnClicked += HandleResetClick;
        startGameButton.OnClicked += HandleStartGameClick;
        backMGFButton.OnClicked += HandleBackMGFClick;
        engageCBButton.OnClicked += HandleEngageCBClick;
        undoButton.OnClicked += HandleUndoClick;

        MGFSceneTransitionPanel.OnBackRequested += HandleBackClicked;
        CBSSceneTransitionPanel.OnBackRequested += HandleCBSBackClicked;
    }
    private void UnbindEvent()
    {
        autoArrangeButton.OnClicked -= HandleAutoArrangeClick;
        resetButton.OnClicked -= HandleResetClick;
        startGameButton.OnClicked -= HandleStartGameClick;
        backMGFButton.OnClicked -= HandleBackMGFClick;
        engageCBButton.OnClicked -= HandleEngageCBClick;
        undoButton.OnClicked -= HandleUndoClick;

        MGFSceneTransitionPanel.OnBackRequested -= HandleBackClicked;
        CBSSceneTransitionPanel.OnBackRequested -= HandleCBSBackClicked;
    }

    private void HandleAutoArrangeClick()
    {
        OnArrangeRequest?.Invoke();
    }
    private void HandleResetClick()
    {
        OnResetRequest?.Invoke();
    }
    private void HandleStartGameClick()
    {
        OnStartGameClicked?.Invoke();
    }
    private void HandleBackMGFClick()
    {
        OnBackMainGameRequest?.Invoke();
    }
    private void HandleEngageCBClick()
    {
        OnChaseBattleRequest?.Invoke();
    }
    private void HandleBackClicked()
    {
        OnBackClicked?.Invoke();
    }
    private void HandleCBSBackClicked()
    {
        OnCBSBackClicked?.Invoke();
    }
    private void HandleUndoClick()
    {
        OnUndoClicked?.Invoke();
    }
    #endregion

    #region 互動內容
    public void ShowSetupPanel()
    {
        startGamePanel.Show();
        setupPanel.Show();
        undoButton.gameObject.SetActive(false);
    }
    public void HideSetupPanel()
    {
        setupPanel.Hide();
        startGamePanel.Hide();
        undoButton.gameObject.SetActive(true);
    }

    public void ShowMGFScenePanel()
    {
        MGFSceneTransitionPanel.Show();
    }
    public void HideMGFScenePanel()
    {
        MGFSceneTransitionPanel.Hide();
    }

    public void ShowCBSScenePanel()
    {
        CBSSceneTransitionPanel.Show();
    }
    public void HideCBSScenePanel()
    {
        CBSSceneTransitionPanel.Hide();
    }

    public void SetUndoButtonInteractable(bool isInteractable)
    {
        if (undoButton != null)
        {
            undoButton.SetInteractable(isInteractable);
        }
    }
    #endregion

    #region 佈陣資訊更新
    public void UpdateDeploymentInfo(int currentCount, int maxCount)
    {
        if (deploymentCountText != null)
        {
            // 根據需求可加入顏色變化，例如超過或等於上限時變紅
            string colorHex = currentCount >= maxCount ? "<color=red>" : "<color=white>";
            deploymentCountText.text = $"[佈陣數量] \n {colorHex}{currentCount}</color> / {maxCount}";
        }
    }
    #endregion
}

public interface IBoardNView
{
    public event System.Action OnArrangeRequest;
    public event System.Action OnResetRequest;
    public event System.Action OnStartGameClicked;
    public event System.Action OnBackMainGameRequest;
    public event System.Action OnChaseBattleRequest;
    public event System.Action OnBackClicked;
    public event System.Action OnCBSBackClicked;
    public event System.Action OnUndoClicked;

    void ShowSetupPanel();
    void HideSetupPanel();
    void ShowMGFScenePanel();
    void ShowCBSScenePanel();
    void HideMGFScenePanel();
    void HideCBSScenePanel();
    void UpdateDeploymentInfo(int currentCount, int maxCount);
    void SetUndoButtonInteractable(bool isInteractable);
}
