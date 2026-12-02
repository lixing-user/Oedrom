using UnityEngine;
using Zenject;
using System;

/// <summary>
/// MGF 場景的音訊表現層：負責決定「何時播」。
/// - 棋子落定時播放落地音效
/// 背景音樂不在這裡處理，由全域的 MusicDirector 依 session state 決定。
/// 「怎麼播」交給 IAudioService，「播什麼」交給 BoardAudioProfile。
/// </summary>
public class BoardAudioPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IAudioService _audio;
    [Inject] private readonly BoardAudioProfile _profile;
    [Inject] private readonly BoardContextId _myContextId;
    [Inject] private readonly IBoardInputService _input;


    public void Initialize()
    {
        //_input.OnPieceSelected += OnPieceSelected;

        //_signalBus.Subscribe<BoardPieceLandedSignal>(OnPieceLanded);
    }
    public void Dispose()
    {
        //_input.OnPieceSelected -= OnPieceSelected;

        //_signalBus?.Unsubscribe<BoardPieceLandedSignal>(OnPieceLanded);
    }

    //private void OnPieceLanded(BoardPieceLandedSignal signal)
    //{
    //    if (signal.ContextId != _myContextId) return;
    //    _profile.PieceLand.Play(_audio);
    //}

    //private void OnPieceSelected(PieceID id) => _profile.PieceSelect.Play(_audio);
}
