using System;
using UnityEngine;

[Serializable]
public sealed class FootstepSoundSet
{
    [SerializeField] private string _displayName;
    [SerializeField] private string[] _walkClipPaths;
    [SerializeField] private string[] _sprintClipPaths;
    [SerializeField] private AudioClip[] _walkClips;
    [SerializeField] private AudioClip[] _sprintClips;

    public string DisplayName => _displayName;

    public AudioClip GetDirectClip(bool running, int stepIndex)
    {
        AudioClip[] clips = running ? _sprintClips : _walkClips;
        return clips != null && clips.Length > 0
            ? clips[stepIndex % clips.Length] : null;
    }

    public string GetClipPath(bool running, int stepIndex)
    {
        string[] paths = running ? _sprintClipPaths : _walkClipPaths;
        return paths != null && paths.Length > 0
            ? paths[stepIndex % paths.Length] : string.Empty;
    }
}
