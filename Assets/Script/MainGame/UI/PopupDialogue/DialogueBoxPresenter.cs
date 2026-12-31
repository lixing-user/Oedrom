using UnityEngine;
using Zenject;

public class DialogueBoxPresenter : MonoBehaviour
{
    [Inject] private IDialogueBoxManager _manager;

    private DialogueBoxView _view;

    #region Initialization and Lifecycle
    void Awake()
    {
        _view = GetComponent<DialogueBoxView>();
        _view.Hide();

        _view.OnConfirmRequested += OnConfirmRequested;
        _manager.OnLineChanged += OnLineChanged;
        _manager.OnDialogueCompleted += OnDialogueCompleted;
    }

    void Start()
    {
        // 若在 Presenter 初始化前就已經有人呼叫 Load()，這裡補刷新一次畫面
        if (_manager.CurrentState == DialogueBoxState.Playing)
        {
            OnLineChanged(0);
        }
    }

    void OnDestroy()
    {
        _view.OnConfirmRequested -= OnConfirmRequested;

        _manager.OnLineChanged -= OnLineChanged;
        _manager.OnDialogueCompleted -= OnDialogueCompleted;
    }
    #endregion

    #region Event Handlers
    private void OnConfirmRequested() => _manager.Advance();

    private void OnLineChanged(int index)
    {
        var line = _manager.GetCurrentLine();
        _view.Show(line.avatarSprite, line.characterName, line.content, line.anchor, line.size);
    }

    private void OnDialogueCompleted() => _view.Hide();
    #endregion
}
