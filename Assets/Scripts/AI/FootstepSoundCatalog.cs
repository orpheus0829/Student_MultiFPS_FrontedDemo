using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class FootstepSoundCatalog : ScriptableObject
{
    private const int ConcreteIndex = 0;
    private const int GrassIndex = 1;
    private const int GravelIndex = 2;
    private const int SandIndex = 4;
    private const float CombatWalkPitch = 1.18f;
    private const float CombatSprintPitch = 1.516f;
    private const float CombatWalkInterval = 0.544f;
    private const float CombatSprintInterval = 0.365f;
    private const float LobbyWalkPitch = 1.174f;
    private const float LobbySprintPitch = 1.529f;
    private const float LobbyWalkInterval = 0.547f;
    private const float LobbySprintInterval = 0.442f;

    [SerializeField] private FootstepSoundSet[] _soundSets;
#if UNITY_EDITOR
    [NonSerialized] private Dictionary<string, AudioClip> _previewClips;
#endif

    public int SoundSetCount => _soundSets?.Length ?? 0;

    public float GetPitch(bool running, bool lobby)
    {
        return lobby ? running ? LobbySprintPitch : LobbyWalkPitch
            : running ? CombatSprintPitch : CombatWalkPitch;
    }

    public float GetInterval(bool running, bool lobby)
    {
        return lobby ? running ? LobbySprintInterval : LobbyWalkInterval
            : running ? CombatSprintInterval : CombatWalkInterval;
    }

    public int GetSoundSetIndex(string sceneName)
    {
        return GetSoundSetIndex(sceneName, false);
    }

    public int GetSoundSetIndex(string sceneName, bool shootingRange)
    {
        if (shootingRange)
        {
            return SandIndex;
        }
        if (string.Equals(sceneName, "example", StringComparison.OrdinalIgnoreCase))
        {
            return GrassIndex;
        }
        if (string.Equals(sceneName, "BattleField2", StringComparison.OrdinalIgnoreCase))
        {
            return SandIndex;
        }
        if (string.Equals(sceneName, "BattleField3", StringComparison.OrdinalIgnoreCase))
        {
            return GravelIndex;
        }
        return ConcreteIndex;
    }

    public AudioClip GetClip(bool running, int stepIndex)
    {
        return GetClip(string.Empty, running, stepIndex);
    }

    public AudioClip GetClip(string sceneName, bool running, int stepIndex)
    {
        return GetClip(sceneName, running, stepIndex, false);
    }

    public AudioClip GetClip(string sceneName, bool running, int stepIndex, bool shootingRange)
    {
        if (SoundSetCount == 0)
        {
            return null;
        }
        int index = GetSoundSetIndex(sceneName, shootingRange);
        FootstepSoundSet set = index < SoundSetCount ? _soundSets[index] : null;
        if (set == null)
        {
            return null;
        }
        AudioClip directClip = set.GetDirectClip(running, stepIndex);
        if (directClip)
        {
            return directClip;
        }
        string path = set.GetClipPath(running, stepIndex);
#if UNITY_EDITOR
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }
        _previewClips ??= new Dictionary<string, AudioClip>();
        if (!_previewClips.TryGetValue(path, out AudioClip clip) || !clip)
        {
            clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            _previewClips[path] = clip;
        }
        return clip;
#else
        return null;
#endif
    }
}
