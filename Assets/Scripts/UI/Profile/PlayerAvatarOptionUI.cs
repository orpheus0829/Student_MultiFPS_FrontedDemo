using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PlayerAvatarOptionUI : MonoBehaviour
{
    [Header("头像选项")]
    [SerializeField] private Button _button;
    [SerializeField] private Image _portrait;
    [SerializeField] private TMP_Text _nameText;
    [SerializeField] private GameObject _selected;

    private string _avatarId;
    private Action<string> _selection;

    private void Awake()
    {
        if (_button)
        {
            _button.onClick.AddListener(Select);
        }
    }

    private void OnDestroy()
    {
        if (_button)
        {
            _button.onClick.RemoveListener(Select);
        }
    }

    public void Bind(string avatarId, string displayName, bool selected, Action<string> selection)
    {
        _avatarId = avatarId;
        _selection = selection;
        if (_nameText)
        {
            _nameText.text = displayName;
        }
        SetSelected(selected);
        SetPortrait(null);
    }

    public void SetPortrait(Sprite sprite)
    {
        if (_portrait)
        {
            _portrait.sprite = sprite;
            _portrait.enabled = sprite;
            _portrait.preserveAspect = true;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_selected)
        {
            _selected.SetActive(selected);
        }
    }

    public bool Matches(string avatarId)
    {
        return string.Equals(_avatarId, avatarId, StringComparison.Ordinal);
    }

    private void Select()
    {
        _selection?.Invoke(_avatarId);
    }
}
