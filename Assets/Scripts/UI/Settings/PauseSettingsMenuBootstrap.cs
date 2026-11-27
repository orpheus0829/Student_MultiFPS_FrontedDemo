using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PauseSettingsMenuBootstrap : MonoBehaviour
{
    private const string MenuResourceId = "ui.settings.pause_menu";
    private static PauseSettingsMenuBootstrap _instance;
    private GameObject _menu;
    private bool _loading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (_instance) return;
        GameObject host = new GameObject(nameof(PauseSettingsMenuBootstrap));
        DontDestroyOnLoad(host);
        _instance = host.AddComponent<PauseSettingsMenuBootstrap>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        TryLoad(SceneManager.GetActiveScene());
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryLoad(scene);
    }

    private void TryLoad(Scene scene)
    {
        if (_menu || _loading ||
            (scene.name != "Lobby" && !scene.name.StartsWith("BattleField", StringComparison.Ordinal)))
            return;
        _ = LoadMenuAsync();
    }

    private async Task LoadMenuAsync()
    {
        _loading = true;
        try
        {
            _menu = await ResourceMgr.instance.InstantiateAsync(MenuResourceId);
            if (_menu)
            {
                DontDestroyOnLoad(_menu);
                if (!_menu.TryGetComponent(out PauseSettingsMenuUI _))
                    Debug.LogError("设置界面 Prefab 缺少 PauseSettingsMenuUI。", _menu);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            _loading = false;
        }
    }
}
