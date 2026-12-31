using ChessPieceCardProduction;
using System;
using UnityEngine;
using Zenject;

public class CardAudioPresenter : IInitializable, IDisposable
{
    [Inject] private readonly IAudioService _audio;
    [Inject] private readonly CardAudioProfile _profile;
    [Inject] private readonly ICardInputManager _inputHandler;
    [Inject] private readonly ICardInputService _inputService;

    private float _lastHoverTime = float.NegativeInfinity;

    public void Initialize()
    {
        _inputHandler.OnCardHovered += OnCardHovered;
        _inputService.OnCardPicked += OnCardPicked;
    }
    public void Dispose()
    {
        _inputHandler.OnCardHovered -= OnCardHovered;
        _inputService.OnCardPicked -= OnCardPicked;
    }

    private void OnCardHovered(CardID cardId)
    {
        // 節流：滑鼠快速掃過一排手牌時，每張牌都會觸發 Enter。
        // 用未縮放時間，暫停遊戲時行為一致。
        float now = Time.unscaledTime;
        if (now - _lastHoverTime < _profile.HoverMinInterval) return;

        _lastHoverTime = now;
        _profile.CardHover.Play(_audio);
    }

    private void OnCardPicked(CardID cardId)
    {
        _profile.CardPick.Play(_audio);
    }
}
