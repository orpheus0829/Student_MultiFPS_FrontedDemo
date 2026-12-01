using System;
using System.Threading.Tasks;
using UnityEngine;

public sealed class LobbyCharacterModelCtrl : MonoBehaviour
{
    [SerializeField] private Transform _modelRoot;
    [SerializeField] private GameObject[] _modelOptions;
    [SerializeField] private string _initialModelId = "character.anbi";
    [SerializeField] private RuntimeAnimatorController _leisureController;
    [SerializeField] private bool _loadInitialAddressableModel;
    private GameObject _loadedModel;
    private Renderer[] _authoredRenderers;
    private bool[] _authoredRendererStates;
    private Animator _authoredAnimator;
    private LobbyPlayerAnimationCtrl _animationCtrl;
    private int _switchRequestVersion;
    private ResourceScope _modelResources;
    public string CurrentModelId { get; private set; }
    public bool ModelOptionsUnavailable
    {
        get { return _modelOptions == null || _modelOptions.Length == 0; }
    }

    private void Awake()
    {
        _modelResources = new ResourceScope(ResourceMgr.instance);
        if (!_modelRoot) _modelRoot = transform;
        CacheAuthoredRenderers();
        _animationCtrl = GetComponent<LobbyPlayerAnimationCtrl>();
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
            _ = LoadModelAsync(_initialModelId, ++_switchRequestVersion);
        }
    }

    private void Start()
    {
        if (!TryGetComponent(out LobbyPlayerInputCtrl input) || !input.enabled)
            return;
        string savedModelId = AccountDataService.Current.LastModelId;
        if (!string.IsNullOrWhiteSpace(savedModelId))
            _ = SwitchModelAsync(savedModelId);
    }

    private void OnDestroy()
    {
        _switchRequestVersion++;
        _modelResources?.Dispose();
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
        int requestVersion = ++_switchRequestVersion;
        if (string.IsNullOrWhiteSpace(modelId)) return;

        // Even when the requested id matches CurrentModelId, this request must
        // invalidate an older Addressables load which may still be in flight.
        // Otherwise the older model can arrive later and replace/duplicate the
        // character the player has just selected.
        bool currentVisualIsValid = string.Equals(modelId, CurrentModelId, StringComparison.Ordinal) &&
            (string.Equals(modelId, "character.anbi", StringComparison.Ordinal)
                ? _authoredAnimator && _authoredAnimator.gameObject.activeInHierarchy
                : _loadedModel && _loadedModel.activeInHierarchy);
        if (currentVisualIsValid) return;
        await LoadModelAsync(modelId, requestVersion);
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

    private async Task LoadModelAsync(string modelId, int requestVersion)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }
        ResourceScope resources = _modelResources;
        if (!this || resources == null || resources.IsDisposed) return;
        if (string.Equals(modelId, "character.anbi", StringComparison.Ordinal))
        {
            if (requestVersion != _switchRequestVersion) return;
            ReleaseLoadedModel(resources);
            SetAuthoredBodyVisible(true);
            if (_authoredAnimator)
            {
                _authoredAnimator.enabled = true;
                _animationCtrl?.SetAnimator(_authoredAnimator);
            }
            CurrentModelId = modelId;
            return;
        }
        GameObject instance;
        try
        {
            if (!this || requestVersion != _switchRequestVersion) return;
            string prefabResourceId = modelId.EndsWith(".prefab", StringComparison.Ordinal)
                ? modelId : modelId + ".prefab";
            instance = await resources.InstantiateAsync(prefabResourceId, _modelRoot);
        }
        catch (System.Exception exception)
        {
            if (this) Debug.LogWarning($"大厅角色模型资源不可用：{modelId}。保留当前大厅身体。\n{exception.Message}", this);
            return;
        }
        if (!instance)
        {
            return;
        }
        if (!this || requestVersion != _switchRequestVersion)
        {
            instance.SetActive(false);
            if (!resources.ReleaseInstance(instance)) Destroy(instance);
            return;
        }
        ReleaseLoadedModel(resources);
        _loadedModel = instance;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = Vector3.one;
        SetLayerRecursively(instance.transform, LayerMask.NameToLayer("ThirdPersonBody"));
        SetAuthoredBodyVisible(false);
        Animator animator = instance.GetComponentInChildren<Animator>(true);
        if (animator)
        {
            CharacterAnimatedFootBinding.Bind(animator);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (_leisureController) animator.runtimeAnimatorController = _leisureController;
            _animationCtrl?.SetAnimator(animator);
        }
        CurrentModelId = modelId;
    }

    private void CacheAuthoredRenderers()
    {
        _authoredRenderers = _modelRoot.GetComponentsInChildren<Renderer>(true);
        _authoredAnimator = _modelRoot.GetComponentInChildren<Animator>(true);
        _authoredRendererStates = new bool[_authoredRenderers.Length];
        int bodyLayer = LayerMask.NameToLayer("ThirdPersonBody");
        for (int i = 0; i < _authoredRenderers.Length; i++)
        {
            _authoredRendererStates[i] = _authoredRenderers[i].enabled;
            if (bodyLayer >= 0) _authoredRenderers[i].gameObject.layer = bodyLayer;
        }
    }

    private void SetAuthoredBodyVisible(bool visible)
    {
        if (_authoredAnimator) _authoredAnimator.gameObject.SetActive(visible);
        for (int i = 0; i < _authoredRenderers.Length; i++)
            if (_authoredRenderers[i]) _authoredRenderers[i].enabled = visible && _authoredRendererStates[i];
    }

    private void ReleaseLoadedModel(ResourceScope resources)
    {
        if (!_loadedModel) return;
        GameObject oldModel = _loadedModel;
        _loadedModel = null;
        oldModel.SetActive(false);
        if (!resources.ReleaseInstance(oldModel)) Destroy(oldModel);
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (!root || layer < 0) return;
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++) children[i].gameObject.layer = layer;
    }
}
