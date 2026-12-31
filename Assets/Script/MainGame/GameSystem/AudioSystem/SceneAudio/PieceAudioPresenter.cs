using System;
using UnityEngine;
using Zenject;

public class PieceAudioPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IAudioService _audio;
    [Inject] private readonly PieceAudioProfile _profile;
    [Inject] private readonly IBoardInputService _input;
    [Inject] private readonly BoardContextId _myContextId;

    private float _lastHoverTime = float.NegativeInfinity;

    public void Initialize()
    {
        _input.OnPieceHovered += OnPieceHovered;
        _input.OnPieceSelected += OnPieceGrabbed;
        _input.OnPiecePlaced += OnPiecePlaced;

        _signalBus.Subscribe<BoardPieceLandedSignal>(OnPieceLanded);
        _signalBus.Subscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
        _signalBus.Subscribe<PiecesSwappedSignal>(OnPiecesSwapped);
    }

    public void Dispose()
    {
        _input.OnPieceHovered -= OnPieceHovered;
        _input.OnPieceSelected -= OnPieceGrabbed;
        _input.OnPiecePlaced -= OnPiecePlaced;

        _signalBus?.TryUnsubscribe<BoardPieceLandedSignal>(OnPieceLanded);
        _signalBus?.TryUnsubscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
        _signalBus?.TryUnsubscribe<PiecesSwappedSignal>(OnPiecesSwapped);
    }

    #region Event & Signal Handlers

    #region Input
    private void OnPieceHovered(PieceID id)
    {
        // 節流：游標快速掃過擁擠的棋盤時，每顆棋子都會觸發一次。
        // 用未縮放時間，暫停遊戲時行為一致。
        float now = Time.unscaledTime;
        if (now - _lastHoverTime < _profile.HoverMinInterval) return;

        _lastHoverTime = now;
        _profile.PieceHover.Play(_audio);
    }

    // OnPieceSelected 實際在按下滑鼠、進入 Pick 狀態的瞬間發出，對音效來說就是「抓取」
    private void OnPieceGrabbed(PieceID id) => _profile.PieceGrab.Play(_audio);

    private void OnPiecePlaced(PieceID id) => _profile.PiecePlace.Play(_audio);
    #endregion

    #region Board Events
    private void OnPieceLanded(BoardPieceLandedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;

        // 吃子的落地用專屬音效；沒設定 clip 時退回一般落地音效
        SfxCue cue = signal.IsCapture && _profile.PieceCapture.HasClip
            ? _profile.PieceCapture
            : _profile.PieceLand;

        cue.Play(_audio);
    }

    private void OnPieceRemovalPresented(PieceRemovalPresentedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;
        _profile.PieceCaptured.Play(_audio);
    }

    private void OnPiecesSwapped(PiecesSwappedSignal signal)
    {
        if (signal.ContextId != _myContextId) return;
        _profile.PieceSwap.Play(_audio);
    }
    #endregion

    #endregion
}
