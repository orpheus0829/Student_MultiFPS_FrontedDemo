using System.Collections.Generic;
using UnityEngine;

public static class FootstepAudioService
{
    private const string CatalogPath = "Combat/FootstepPreviewCatalog";
    private static readonly List<AudioSource> Sources = new List<AudioSource>();
    private static FootstepSoundCatalog _catalog;
    private static int _stepIndex;

    public static FootstepSoundCatalog Catalog
    {
        get
        {
            if (!_catalog)
            {
                _catalog = Resources.Load<FootstepSoundCatalog>(CatalogPath);
            }
            return _catalog;
        }
    }

    public static float GetStepInterval(bool running)
    {
        return GetStepInterval(running, false);
    }

    public static float GetStepInterval(bool running, bool lobby)
    {
        if (!Catalog)
        {
            return lobby ? running ? 0.442f : 0.547f
                : running ? 0.365f : 0.544f;
        }
        return Catalog.GetInterval(running, lobby);
    }

    public static void Play(Vector3 position, float radius, bool running, string sceneName)
    {
        Play(position, radius, running, sceneName, false);
    }

    public static void Play(Vector3 position, float radius, bool running,
        string sceneName, bool lobby)
    {
        Play(position, radius, running, sceneName, lobby, false);
    }

    public static void Play(Vector3 position, float radius, bool running,
        string sceneName, bool lobby, bool shootingRange)
    {
        AudioClip clip = Catalog
            ? Catalog.GetClip(sceneName, running, _stepIndex++, shootingRange)
            : null;
        if (!clip)
        {
            return;
        }
        AudioSource source = GetAvailableSource();
        source.transform.position = position;
        source.clip = clip;
        source.maxDistance = radius;
        source.pitch = Catalog.GetPitch(running, lobby);
        AudioMgr.instance.PlayOneShot(source, clip, GJAudioBus.CombatSfx);
    }

    private static AudioSource GetAvailableSource()
    {
        for (int i = 0; i < Sources.Count; i++)
        {
            if (!Sources[i])
            {
                Sources.RemoveAt(i--);
                continue;
            }
            if (!Sources[i].isPlaying)
            {
                return Sources[i];
            }
        }
        GameObject sourceObject = new GameObject("脚步音效");
        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 0.8f;
        source.dopplerLevel = 0f;
        Sources.Add(source);
        return source;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        _catalog = null;
        _stepIndex = 0;
        Sources.Clear();
    }
}
