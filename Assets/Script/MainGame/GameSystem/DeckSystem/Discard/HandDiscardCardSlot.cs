using System;
using ChessPieceCardProduction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public struct HandDiscardUIData
{
    public CardID CardId;
    public ChessPieceType Type;
    public string DisplayName;
    public Sprite Icon;
    public bool IsBroken;
}

public class HandDiscardCardSlot : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private GameObject brokenOverlay;
    [SerializeField] private GameObject selectionOverlay;
    [SerializeField] private Toggle toggle;

    public event Action<CardID, bool> OnToggleChanged;

    private CardID _currentCardId;
    private bool _isSelected;

    public bool IsSelected => _isSelected;

    private void Awake()
    {
        if (toggle != null)
        {
            toggle.onValueChanged.AddListener(HandleToggleValueChanged);
        }
    }

    private void OnDestroy()
    {
        if (toggle != null)
        {
            toggle.onValueChanged.RemoveListener(HandleToggleValueChanged);
        }
    }

    public void Setup(HandDiscardUIData data)
    {
        _currentCardId = data.CardId;
        _isSelected = false;

        if (toggle != null)
        {
            toggle.SetIsOnWithoutNotify(false);
            toggle.interactable = true;
        }

        if (nameText != null)
            nameText.text = data.DisplayName;

        if (iconImage != null)
        {
            iconImage.sprite = data.Icon;
            iconImage.enabled = data.Icon != null;
        }

        if (brokenOverlay != null)
            brokenOverlay.SetActive(data.IsBroken);

        if (selectionOverlay != null)
            selectionOverlay.SetActive(false);
    }

    private void HandleToggleValueChanged(bool isOn)
    {
        _isSelected = isOn;

        if (selectionOverlay != null)
            selectionOverlay.SetActive(_isSelected);

        OnToggleChanged?.Invoke(_currentCardId, _isSelected);
    }

    public void SetInteractable(bool interactable)
    {
        if (toggle != null)
            toggle.interactable = interactable;
    }

    public void Show() => gameObject.SetActive(true);
    public void Hide() => gameObject.SetActive(false);
}