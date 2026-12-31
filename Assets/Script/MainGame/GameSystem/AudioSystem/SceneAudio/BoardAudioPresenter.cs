using UnityEngine;
using Zenject;
using System;

/// <summary>
/// MGF 場景的音訊表現層：負責決定「何時播」。
/// 背景音樂不在這裡處理，由全域的 MusicDirector 依 session state 決定。
/// 「怎麼播」交給 IAudioService，「播什麼」交給 BoardAudioProfile。
/// </summary>
public class BoardAudioPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IAudioService _audio;
    [Inject] private readonly BoardAudioProfile _profile;
    [InjectOptional] private readonly IFlowBannerEvents _flowBanners;

    public void Initialize()
    {
        if (_flowBanners != null)
            _flowBanners.OnBannerPlayed += OnBannerPlayed;
    }

    public void Dispose()
    {
        if (_flowBanners != null)
            _flowBanners.OnBannerPlayed -= OnBannerPlayed;
    }

    private void OnBannerPlayed(FlowTransitionType type)
    {
        switch (type)
        {
            case FlowTransitionType.TurnChange:
                _profile.TurnBanner?.Play(_audio);
                break;

            case FlowTransitionType.PhaseChange:
                _profile.PhaseBanner?.Play(_audio);
                break;
        }
    }
}
