using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public sealed class LobbyPlayerInputCtrl : MonoBehaviour
{
    [SerializeField] private InputActionCatalogSO _inputCatalog;
    private bool _sprintHeld;
    private readonly HashSet<object> _blockOwners = new HashSet<object>();
    public event Action<PlayerInputCommand> CommandIssued;

    public bool IsGameplayInputBlocked
    {
        get { return _blockOwners.Count > 0; }
    }

    private void OnEnable()
    {
        InputMgr.instance.Configure(_inputCatalog);
    }

    private void Update()
    {
        if (_blockOwners.Count > 0)
        {
            return;
        }
        CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Move, PlayerInputPhase.Performed, InputMgr.instance.ReadVector2(GJInputAction.Move)));
        CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Look, PlayerInputPhase.Performed, InputMgr.instance.ReadVector2(GJInputAction.Look)));
        EmitButton(GJInputAction.Sprint);
        EmitButton(GJInputAction.Interact);
        EmitButton(GJInputAction.Scoreboard);
        EmitButton(GJInputAction.Settings);
    }

    public void SetGameplayInputBlocked(object owner, bool blocked)
    {
        if (owner == null)
        {
            return;
        }
        if (blocked)
        {
            _blockOwners.Add(owner);
            _sprintHeld = false;
        }
        else
        {
            _blockOwners.Remove(owner);
        }
    }

    private void OnDisable()
    {
        if (_sprintHeld)
        {
            _sprintHeld = false;
            CommandIssued?.Invoke(new PlayerInputCommand(GJInputAction.Sprint, PlayerInputPhase.Canceled));
        }
    }

    private void EmitButton(GJInputAction action)
    {
        if (!InputMgr.instance.WasPressedThisFrame(action) && !InputMgr.instance.WasReleasedThisFrame(action))
        {
            return;
        }
        bool pressed = !InputMgr.instance.WasReleasedThisFrame(action);
        if (action == GJInputAction.Sprint)
        {
            _sprintHeld = pressed;
        }
        CommandIssued?.Invoke(new PlayerInputCommand(action, pressed ? PlayerInputPhase.Started : PlayerInputPhase.Canceled));
    }
}
