using System;
using Systems.SceneManagement;
using UnityEngine;
using Zenject;


/// <summary>
/// 全域音樂決策者：負責「現在該放哪首背景音樂」。
/// - 只依 GameSessionState 決定（大廳、MGF、戰鬥、商店、結局），Story 場景內的音樂仍由 StoryAudio 管。
/// - 純觀察者：不被任何流程等待，也不影響遊戲邏輯。
/// - 「怎麼播」交給 IAudioService，「放什麼」交給 GameMusicProfile。
/// </summary>
public class MusicDirector : IInitializable, IDisposable
{
    [Inject] private readonly IAudioService _audio;
    [Inject] private readonly GameMusicProfile _profile;
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly GameSessionStateMachine _sessionMachine;

    #region Life Cycle & Signal Handling
    public void Initialize()
    {
        _signalBus.Subscribe<GameSessionStateChangedSignal>(OnSessionStateChanged);
        _signalBus.Subscribe<ChangeBattleTypeSignal>(OnBattleTypeChanged);

        if (SceneController.Instance == null)
        {
            // 此時狀態機停在預設的 MainMenu，不該放大廳音樂。
            Debug.Log("[MusicDirector] 找不到 SceneController（單場景測試），略過開機音樂。");
            return;
        }

        Apply(_sessionMachine.CurrentState, _sessionMachine.GetCurrentBattleType());
    }
    public void Dispose()
    {
        _signalBus?.Unsubscribe<GameSessionStateChangedSignal>(OnSessionStateChanged);
        _signalBus?.Unsubscribe<ChangeBattleTypeSignal>(OnBattleTypeChanged);
    }

    private void OnSessionStateChanged(GameSessionStateChangedSignal signal)
    {
        // 進入戰鬥時，戰鬥類型在發 signal 之前就已設定好，可直接向狀態機查詢。
        Apply(signal.NextState, _sessionMachine.GetCurrentBattleType());
    }

    private void OnBattleTypeChanged(ChangeBattleTypeSignal signal)
    {
        // 與狀態機自己的判斷一致：不在戰鬥狀態時，這個 signal 沒有意義。
        if (_sessionMachine.CurrentState != GameSessionState.Battle) return;

        Apply(GameSessionState.Battle, signal.NewBattleType);
    }
    #endregion

    private void Apply(GameSessionState state, BattleType battleType)
    {
    //    // 戰鬥類型有指定曲子時優先使用
    //    if (state == GameSessionState.Battle &&
    //        _profile.TryGetBattleOverride(battleType, out MusicCue battleCue))
    //    {
    //        Debug.Log($"[MusicDirector] Battle({battleType}) -> 使用戰鬥類型專屬音樂");
    //        battleCue.Play(_audio);
    //        return;
    //    }

    //    // 沒列在設定檔的狀態 = Keep
    //    if (!_profile.TryGetSession(state, out SessionMusicEntry entry))
    //    {
    //        Debug.Log($"[MusicDirector] {state} -> 未設定，維持目前音樂");
    //        return;
    //    }

    //    Debug.Log($"[MusicDirector] {state} -> {entry.Behavior}");

    //    switch (entry.Behavior)
    //    {
    //        case MusicBehavior.Play:
    //            entry.Music.Play(_audio);
    //            break;

    //        case MusicBehavior.Stop:
    //            entry.Music.Stop(_audio);
    //            break;

    //        case MusicBehavior.Keep:
    //        default:
    //            break;
    //    }
    }
}
