using System;
using System.Threading.Tasks;
using UnityEngine;

public sealed class LobbyCharacterModelCtrl : MonoBehaviour
{
    [SerializeField] private Transform _modelRoot;
    [SerializeField] private GameObject[] _modelOptions;
    [SerializeField] private string[] _modelResourceIds = { "character.anbi" };
    [SerializeField] private string _initialModelId = "character.anbi";
    [SerializeField] private RuntimeAnimatorController _leisureController;
    [SerializeField] private bool _loadInitialAddressableModel;
    private GameObject _loadedModel;
    public string CurrentModelId { get; private set; }
    public bool ModelOptionsUnavailable
    {
        get { return _modelOptions == null || _modelOptions.Length == 0; }
    }

    private void Awake()
    {
        if (!_modelRoot) _modelRoot = transform;
        CurrentModelId = _initialModelId;
        ApplyModel(0);
        // Some lobby prefabs use an authored child instead of an addressable
        // model option. Read that visible child so a round-trip to combat does
        // not incorrectly reset the identity to the default Anbi slot.
        string authoredModelId = FindAuthoredModelId();
        if (!string.IsNullOrWhiteSpace(authoredModelId))
        {
            CurrentModelId = authoredModelId;
        }
        Animator fallbackAnimator = _modelRoot.GetComponentInChildren<Animator>(true);
        if (fallbackAnimator)
        {
            fallbackAnimator.applyRootMotion = false;
            fallbackAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (_leisureController) fallbackAnimator.runtimeAnimatorController = _leisureController;
        }
        if (_loadInitialAddressableModel)
        {
            _ = LoadModelAsync(_initialModelId);
        }
    }

    public void ApplyModel(int index)
    {
        if (_modelOptions == null || _modelOptions.Length == 0) return;
        index = Mathf.Clamp(index, 0, _modelOptions.Length - 1);
        for (int i = 0; i < _modelOptions.Length; i++)
        {
            if (_modelOptions[i]) _modelOptions[i].SetActive(i == index);
        }
    }

    public async Task SwitchModelAsync(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId) || modelId == CurrentModelId)
        {
            return;
        }
        await LoadModelAsync(modelId);
    }

    private string FindAuthoredModelId()
    {
        string[] names = { "Anbi", "Ellen", "Zhuyuan", "Belle" };
        Transform[] descendants = _modelRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            Transform candidate = descendants[i];
            if (candidate == _modelRoot) continue;
            for (int j = 0; j < names.Length; j++)
            {
                if (string.Equals(candidate.name, names[j], StringComparison.OrdinalIgnoreCase))
                {
                    return "character." + names[j].ToLowerInvariant();
                }
            }
        }
        return string.Empty;
    }

    private async Task LoadModelAsync(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }
        ResourceMgr resources = ResourceMgr.instance;
        GameObject instance;
        try
        {
            await resources.InitializeAsync();
            instance = await resources.InstantiateAsync(modelId, _modelRoot);
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"大厅角色模型资源不可用：{modelId}。保留当前大厅身体。\n{exception.Message}", this);
            return;
        }
        if (!instance)
        {
            return;
        }
        if (_loadedModel)
        {
            resources.ReleaseInstance(_loadedModel);
        }
        _loadedModel = instance;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = Vector3.one;
        Animator animator = instance.GetComponentInChildren<Animator>(true);
        if (animator)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (_leisureController) animator.runtimeAnimatorController = _leisureController;
        }
        CurrentModelId = modelId;
    }
}
