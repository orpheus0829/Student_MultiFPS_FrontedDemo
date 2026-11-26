using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class CharacterToonMaterialSlot
{
    [SerializeField] private string _prefabPath;
    [SerializeField] private string _rendererPath;
    [SerializeField] private int _materialIndex;
    [SerializeField] private Material _originalMaterial;
    [SerializeField] private Material _toonMaterial;
    [SerializeField] private bool _hadOriginalOverride;

    public string PrefabPath
    {
        get
        {
            return _prefabPath;
        }
    }

    public string RendererPath
    {
        get
        {
            return _rendererPath;
        }
    }

    public int MaterialIndex
    {
        get
        {
            return _materialIndex;
        }
    }

    public Material OriginalMaterial
    {
        get
        {
            return _originalMaterial;
        }
    }

    public Material ToonMaterial
    {
        get
        {
            return _toonMaterial;
        }
    }

    public bool HadOriginalOverride
    {
        get
        {
            return _hadOriginalOverride;
        }
    }

    public CharacterToonMaterialSlot(
        string prefabPath,
        string rendererPath,
        int materialIndex,
        Material originalMaterial,
        Material toonMaterial,
        bool hadOriginalOverride)
    {
        _prefabPath = prefabPath;
        _rendererPath = rendererPath;
        _materialIndex = materialIndex;
        _originalMaterial = originalMaterial;
        _toonMaterial = toonMaterial;
        _hadOriginalOverride = hadOriginalOverride;
    }
}

public sealed class CharacterToonPreviewCatalog : ScriptableObject
{
    [SerializeField] private bool _isApplied;
    [SerializeField] private List<CharacterToonMaterialSlot> _materialSlots = new List<CharacterToonMaterialSlot>();
    [SerializeField] private List<string> _originalNullOverrideKeys = new List<string>();
    [SerializeField] private List<string> _generatedNullOverrideKeys = new List<string>();

    public bool IsApplied
    {
        get
        {
            return _isApplied;
        }
    }

    public IReadOnlyList<CharacterToonMaterialSlot> MaterialSlots
    {
        get
        {
            return _materialSlots;
        }
    }

    public IReadOnlyList<string> OriginalNullOverrideKeys
    {
        get
        {
            return _originalNullOverrideKeys;
        }
    }

    public IReadOnlyList<string> GeneratedNullOverrideKeys
    {
        get
        {
            return _generatedNullOverrideKeys;
        }
    }

    public void ReplaceSlots(List<CharacterToonMaterialSlot> materialSlots)
    {
        _materialSlots = materialSlots;
    }

    public void SetApplied(bool isApplied)
    {
        _isApplied = isApplied;
    }

    public void ReplaceOriginalNullOverrideKeys(List<string> keys)
    {
        _originalNullOverrideKeys = keys;
    }

    public void ReplaceGeneratedNullOverrideKeys(List<string> keys)
    {
        _generatedNullOverrideKeys = keys;
    }
}
