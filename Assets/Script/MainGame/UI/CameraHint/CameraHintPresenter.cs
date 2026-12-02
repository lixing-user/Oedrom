using GLTFast.Schema;
using UnityEngine;
using Zenject;

public class CameraHintPresenter : MonoBehaviour
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly ICameraPresenter _camera;
    [Inject] private readonly CameraHintLocalization _text;

    [Tooltip("此場景支援顯示提示的視角（不含的視角不會顯示提示）")]
    [SerializeField]
    private CameraMode[] _enabledModes =
   {
        CameraMode.Default, CameraMode.TopView, CameraMode.Freelook,
        CameraMode.Focus, CameraMode.FocusEnemy
    };

    private ICameraHintView _view;
    private bool Has(CameraMode m) => System.Array.IndexOf(_enabledModes, m) >= 0;


    #region Lifecycle
    private void Awake()
    {
        _view = GetComponent<ICameraHintView>();
        _signalBus.Subscribe<CameraModeChangedSignal>(OnCameraModeChanged);
    }

    private void OnDestroy()
    {
        _signalBus.Unsubscribe<CameraModeChangedSignal>(OnCameraModeChanged);
    }

    private void Start() => _view.ShowCameraHint(GetHintText(_camera.CurrentMode));
    #endregion

    private void OnCameraModeChanged(CameraModeChangedSignal signal)
    {
        _view.ShowCameraHint(GetHintText(signal.NewMode));
    }

    private string GetHintText(CameraMode mode)
    {
        if (!Has(mode)) return string.Empty;

        return mode switch
        {
            CameraMode.Default => _text.BuildHint("mode_default",
                "act_free",
                Has(CameraMode.TopView) ? "act_topview" : null,
                "act_focus"),
            CameraMode.TopView => _text.BuildHint("mode_topview", "act_back_or_t"),
            CameraMode.Freelook => _text.BuildHint("mode_freelook", "act_back", "act_rotate", "act_zoom"),
            CameraMode.Focus => _text.BuildHint("mode_focus", "act_back"),
            CameraMode.FocusEnemy => _text.BuildHint("mode_focus_enemy", "act_back"),
            _ => string.Empty   // Opening / Uninitialized
        };
    }
}
