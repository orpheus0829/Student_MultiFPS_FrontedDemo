using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BombEntity))]
public sealed class BombDefuseInteraction : MonoBehaviour, IWorldInteraction
{
    private BombEntity _bomb;

    private void Awake()
    {
        TryGetComponent(out _bomb);
    }

    public bool CanInteract(GameObject interactor)
    {
        if (!interactor || !_bomb || _bomb.State != BombEntityState.Planted ||
            !interactor.TryGetComponent(out PlayerInfo player))
        {
            return false;
        }

        MatchManager match = MatchManager.Current;
        BombRules rules = match ? match.BombRuntime : null;
        return rules && rules.Bomb == _bomb && rules.CanDefuse(player) &&
            (!rules.ActiveDefuser || rules.ActiveDefuser == player);
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor) ||
            !interactor.TryGetComponent(out BombInteractCtrl interaction))
        {
            return;
        }

        interaction.TryBeginDefuse();
    }
}
