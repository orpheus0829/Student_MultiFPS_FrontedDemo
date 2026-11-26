using UnityEngine;

[DisallowMultipleComponent]
public sealed class NameStartSceneUI : MonoBehaviour
{
    [SerializeField] private NameEntryForm _form;

    private void Start()
    {
        GameplayEventSystemUtility.Ensure();
        if (_form)
        {
            _form.Configure(EnterLobby);
        }
    }

    private void EnterLobby()
    {
        SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
    }
}
