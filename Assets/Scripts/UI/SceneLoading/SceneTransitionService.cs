using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneTransitionService
{
    public const string ViewResourceId = "ui.scene_loading.prefab";
    public const string LobbyResourceId = "scene.lobby";
    public const string NameStartResourceId = "scene.name_start";

    private static bool _isLoading;

    public static bool IsLoading { get { return _isLoading; } }
    public static event Action SceneReplacementStarting;

    public static bool LoadScene(string sceneResourceId, Action<Scene> onLoaded = null)
    {
        if (_isLoading || string.IsNullOrWhiteSpace(sceneResourceId))
        {
            return false;
        }

        _isLoading = true;
        _ = RunTransitionAsync(sceneResourceId, onLoaded);
        return true;
    }

    private static async Task RunTransitionAsync(string sceneResourceId,
        Action<Scene> onLoaded)
    {
        GameObject instance = null;
        try
        {
            instance = await ResourceMgr.instance.InstantiateAsync(ViewResourceId);
            if (!instance || !instance.TryGetComponent(out SceneTransitionView view))
            {
                throw new InvalidOperationException("场景加载界面预制体缺少 SceneTransitionView。");
            }

            UnityEngine.Object.DontDestroyOnLoad(instance);
            await view.PlayAsync(sceneResourceId, onLoaded, NotifySceneReplacementStarting);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            if (instance)
            {
                ResourceMgr.instance.ReleaseInstance(instance);
            }
            _isLoading = false;
        }
    }

    private static void NotifySceneReplacementStarting()
    {
        SceneReplacementStarting?.Invoke();
    }
}
