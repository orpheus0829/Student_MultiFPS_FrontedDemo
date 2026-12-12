using System;
using UnityEngine;

[Serializable]
public sealed class FootstepSoundSet
{
    [SerializeField] private string _displayName;
    [SerializeField, ResourceId(typeof(AudioClip))] private string _walkResourceId;
    [SerializeField, ResourceId(typeof(AudioClip))] private string _sprintResourceId;

    public string DisplayName => _displayName;

    public string GetResourceId(bool running)
    {
        return running ? _sprintResourceId : _walkResourceId;
    }
}
