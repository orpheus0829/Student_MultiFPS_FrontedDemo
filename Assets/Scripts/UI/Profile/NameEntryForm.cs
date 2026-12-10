using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NameEntryForm : MonoBehaviour
{
    [Header("命名表单")]
    [SerializeField] private TMP_InputField _nameInput;
    [SerializeField] private Button _applyButton;
    [SerializeField] private TMP_Text _message;

    private Action _applied;

    private void Awake()
    {
        if (!_nameInput || !_applyButton || !_message)
        {
            Debug.LogError(name + " 命名表单引用不完整。", this);
            enabled = false;
            return;
        }
        _applyButton.onClick.AddListener(Apply);
    }

    private void OnDestroy()
    {
        if (_applyButton)
        {
            _applyButton.onClick.RemoveListener(Apply);
        }
    }

    public void Configure(Action applied)
    {
        _applied = applied;
        _nameInput.text = LocalPlayerNameService.CurrentName;
        _message.text = string.Empty;
        _nameInput.ActivateInputField();
    }

    private void Apply()
    {
        if (!LocalPlayerNameService.TrySetName(_nameInput.text))
        {
            _message.text = "请输入 1～16 个字符的名字";
            return;
        }

        _message.text = string.Empty;
        _applied?.Invoke();
    }
}
