using UnityEngine;

public class StartGameUIView : MonoBehaviour, ISGUIView
{
    [Header("Buttons")]
    [SerializeField] private ButtonView startGameButton;
    [SerializeField] private ButtonView loadGameButton;

    public event System.Action OnStartGameClicked;
    public event System.Action OnLoadGameClicked;

    void Start()
    {
        startGameButton.OnClicked += HandleStartGameClicked;
        loadGameButton.OnClicked += HandleLoadGameClicked;
        BindDebugButton();
    }

    void OnDestroy()
    {
        startGameButton.OnClicked -= HandleStartGameClicked;
        loadGameButton.OnClicked -= HandleLoadGameClicked;
        UnbindDebugButton();
    }

    #region Event Handlers
    private void HandleStartGameClicked()
    {
        OnStartGameClicked?.Invoke();
    }

    private void HandleLoadGameClicked()
    {
        OnLoadGameClicked?.Invoke();
    }
    #endregion

    #region Debug¡]¥¼¨Ó§R°£
    [SerializeField] private ButtonView DebugRunButton;

    public event System.Action OnDebugRunClicked;

    private void BindDebugButton()
    {
        DebugRunButton.OnClicked += HandleDebugRunClicked;
    }
    private void UnbindDebugButton()
    {
        DebugRunButton.OnClicked -= HandleDebugRunClicked;
    }

    private void HandleDebugRunClicked()
    {
        OnDebugRunClicked?.Invoke();
    }
    #endregion
}

public interface ISGUIView
{
    event System.Action OnStartGameClicked;
    event System.Action OnLoadGameClicked;

    event System.Action OnDebugRunClicked;
}