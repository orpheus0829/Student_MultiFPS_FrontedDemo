using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class DroppedWeaponSimulationState
{
    public string ObjectId;
    public string WeaponResourceId;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public float RemainingLifetime;
    public bool IsKinematic;
    public bool IsSleeping;
}

[DisallowMultipleComponent]
public sealed class DroppedWeaponEntity : MonoBehaviour, IWorldInteraction
{
    public const float DefaultLifetimeSeconds = 15f;

    private static readonly List<DroppedWeaponEntity> All =
        new List<DroppedWeaponEntity>();
    [SerializeField] private string _weaponResourceId;
    [SerializeField] private int _magazineAmmo;
    [SerializeField] private int _reserveAmmo;
    [SerializeField, Min(1f), InspectorName("自动清理秒数")]
    private float _lifetimeSeconds = DefaultLifetimeSeconds;
    private bool _isBeingPickedUp;
    private Vector3 _pendingVelocity;
    private float _expiresAt;

    public string WeaponResourceId { get { return _weaponResourceId; } }
    public int MagazineAmmo { get { return _magazineAmmo; } }
    public int ReserveAmmo { get { return _reserveAmmo; } }

    public static List<DroppedWeaponSimulationState> CaptureSimulationStates(
        GameplaySimulationContext simulation)
    {
        List<DroppedWeaponSimulationState> result = new List<DroppedWeaponSimulationState>();
        for (int i = 0; i < All.Count; i++)
        {
            DroppedWeaponEntity entity = All[i];
            if (!entity || !entity.isActiveAndEnabled ||
                GameplaySimulation.GetContext(entity) != simulation) continue;
            Rigidbody body = entity.GetComponent<Rigidbody>();
            result.Add(new DroppedWeaponSimulationState
            {
                ObjectId = simulation.GetObjectId(entity.gameObject),
                WeaponResourceId = entity._weaponResourceId,
                MagazineAmmo = entity._magazineAmmo,
                ReserveAmmo = entity._reserveAmmo,
                Position = entity.transform.position,
                Rotation = entity.transform.rotation,
                Scale = entity.transform.localScale,
                Velocity = body ? body.linearVelocity : Vector3.zero,
                AngularVelocity = body ? body.angularVelocity : Vector3.zero,
                IsKinematic = body && body.isKinematic,
                IsSleeping = body && body.IsSleeping(),
                RemainingLifetime = Mathf.Max(0f, entity._expiresAt - simulation.UnscaledTime)
            });
        }
        return result;
    }

    public static DroppedWeaponEntity RestoreSimulationState(
        DroppedWeaponSimulationState state, GameplaySimulationContext simulation, GameObject modelPrefab)
    {
        if (state == null || simulation == null || string.IsNullOrWhiteSpace(state.ObjectId))
            throw new ArgumentException("掉落武器快照缺少身份。");
        DroppedWeaponEntity entity = CreateFromModel(modelPrefab, state.WeaponResourceId,
            state.MagazineAmmo, state.ReserveAmmo, state.Position, state.Rotation,
            Vector3.zero, false, null, simulation, state.ObjectId);
        if (!entity) throw new InvalidOperationException("无法恢复掉落武器：" + state.WeaponResourceId);
        entity.transform.localScale = state.Scale;
        entity.Publish();
        entity._expiresAt = simulation.UnscaledTime + state.RemainingLifetime;
        Rigidbody body = entity.GetComponent<Rigidbody>();
        body.isKinematic = state.IsKinematic;
        if (!body.isKinematic)
        {
            body.linearVelocity = state.Velocity;
            body.angularVelocity = state.AngularVelocity;
            if (state.IsSleeping) body.Sleep();
            else body.WakeUp();
        }
        return entity;
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        float lifetime = simulation != null && simulation.IsReplay
            ? simulation.DroppedWeaponLifetimeSeconds : _lifetimeSeconds;
        _expiresAt = GameplaySimulation.UnscaledTime(this) + lifetime;
    }

    private void Update()
    {
        if (!GameplaySimulation.BeginStep(this, nameof(Update)))
        {
            return;
        }
        if (GameplaySimulation.UnscaledTime(this) >= _expiresAt)
        {
            RemoveExpired();
        }
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    private void RemoveExpired()
    {
        if (this)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i] && !GameplaySimulation.IsReplay(All[i]))
            {
                DroppedWeaponEntity entity = All[i];
                All.RemoveAt(i);
                entity.gameObject.SetActive(false);
                Destroy(entity.gameObject);
            }
        }
    }

    public static void ClearInScene(UnityEngine.SceneManagement.Scene scene)
    {
        if (!scene.IsValid())
        {
            return;
        }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            DroppedWeaponEntity entity = All[i];
            if (!entity || GameplaySimulation.GetScene(entity) != scene)
            {
                continue;
            }
            All.RemoveAt(i);
            entity.gameObject.SetActive(false);
            Destroy(entity.gameObject);
        }
    }

    public bool CanInteract(GameObject interactor)
    {
        return !_isBeingPickedUp && interactor && interactor.scene == gameObject.scene &&
            interactor.TryGetComponent(out PlayerWeaponWorldInteractionCtrl interactionCtrl) &&
            !interactionCtrl.IsBusy && !interactionCtrl.IsWeaponPickupLocked;
    }

    public async void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor) ||
            !interactor.TryGetComponent(out PlayerWeaponWorldInteractionCtrl interactionCtrl))
        {
            return;
        }

        _isBeingPickedUp = true;
        bool acquired;
        try
        {
            acquired = await GameplaySimulation.AwaitAsync(this,
                interactionCtrl.TryAcquireDroppedWeaponAsync(_weaponResourceId, _magazineAmmo, _reserveAmmo),
                "dropped_weapon.pickup");
        }
        catch (OperationCanceledException)
        {
            if (this) _isBeingPickedUp = false;
            return;
        }
        if (!this)
        {
            return;
        }

        if (acquired)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        _isBeingPickedUp = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        All.Clear();
    }

    public static DroppedWeaponEntity Create(
        PlayerWeaponViewCtrl sourceView,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Vector3 impulse)
    {
        if (!sourceView || !sourceView.ThirdPersonWeapon ||
            string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return null;
        }

        return CreateFromModel(sourceView.ThirdPersonWeapon, weaponResourceId,
            magazineAmmo, reserveAmmo, position,
            sourceView.ThirdPersonWeapon.transform.rotation, impulse);
    }

    public static DroppedWeaponEntity CreateFromModel(
        GameObject sourceModel,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse)
    {
        return CreateFromModel(sourceModel, weaponResourceId, magazineAmmo,
            reserveAmmo, position, rotation, impulse, true);
    }

    private static DroppedWeaponEntity CreateFromModel(
        GameObject sourceModel,
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse,
        bool publishImmediately,
        Component owner = null,
        GameplaySimulationContext restoringContext = null,
        string restoredId = null)
    {
        if (!sourceModel || string.IsNullOrWhiteSpace(weaponResourceId)) return null;
        GameObject dropped = Instantiate(sourceModel, position, rotation);
        if (restoringContext != null)
        {
            SceneManager.MoveGameObjectToScene(dropped, restoringContext.Scene);
            restoringContext.RegisterObject(restoredId, dropped);
        }
        else
        {
            GameplaySimulation.RegisterSpawn(owner ? owner : sourceModel.transform, dropped, "dropped_weapon");
        }
        if (!publishImmediately) dropped.SetActive(false);
        dropped.name = "掉落武器";
        dropped.transform.SetParent(null, true);

        Animator[] animators = dropped.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++) animators[i].enabled = false;
        WeaponBoneVisibilityCtrl[] visibilityControls =
            dropped.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true);
        for (int i = 0; i < visibilityControls.Length; i++)
        {
            visibilityControls[i].HideConfiguredBonesNow();
        }
        MonoBehaviour[] behaviours = dropped.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++) behaviours[i].enabled = false;
        Collider[] oldColliders = dropped.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < oldColliders.Length; i++) oldColliders[i].enabled = false;

        Renderer[] renderers = dropped.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = default;
        bool hasModelBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (!IsWeaponModelRenderer(renderer, dropped.transform))
            {
                continue;
            }

            EncapsulateRendererBounds(dropped.transform, renderer, ref bounds, ref hasModelBounds);
        }

        if (!hasModelBounds)
        {
            dropped.SetActive(false);
            Destroy(dropped);
            return null;
        }

        BoxCollider collider = dropped.AddComponent<BoxCollider>();
        collider.center = bounds.center;
        Vector3 colliderSize = bounds.size;
        collider.size = new Vector3(
            Mathf.Max(0.08f, colliderSize.x),
            Mathf.Max(0.08f, colliderSize.y),
            Mathf.Max(0.08f, colliderSize.z));
        Rigidbody body = dropped.AddComponent<Rigidbody>();
        body.mass = 2f;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        if (publishImmediately)
        {
            body.AddForce(impulse, ForceMode.VelocityChange);
        }

        DroppedWeaponEntity entity = dropped.AddComponent<DroppedWeaponEntity>();
        entity._weaponResourceId = weaponResourceId;
        entity._magazineAmmo = Mathf.Max(0, magazineAmmo);
        entity._reserveAmmo = Mathf.Max(0, reserveAmmo);
        entity._pendingVelocity = publishImmediately ? Vector3.zero : impulse;
        WorldInteractable interactable = dropped.AddComponent<WorldInteractable>();
        interactable.Configure(
            "拾取",
            GJInputAction.Interact,
            entity,
            3.2f);
        IgnorePlayerCollisions(dropped);
        return entity;
    }

    public bool Publish()
    {
        if (!this) return false;
        GameplaySimulationContext simulation = GameplaySimulation.GetContext(this);
        if (simulation != null && !simulation.IsPlayable && !simulation.IsBootstrapping)
        {
            RemoveExpired();
            return false;
        }
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            if (TryGetComponent(out Rigidbody body))
            {
                body.AddForce(_pendingVelocity, ForceMode.VelocityChange);
            }
            _pendingVelocity = Vector3.zero;
        }
        return true;
    }

    private static void EncapsulateRendererBounds(
        Transform root,
        Renderer renderer,
        ref Bounds combined,
        ref bool hasBounds)
    {
        Bounds local = renderer.localBounds;
        Vector3 center = local.center;
        Vector3 extents = local.extents;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 rendererPoint = center + Vector3.Scale(
                        extents, new Vector3(x, y, z));
                    Vector3 rootPoint = root.InverseTransformPoint(
                        renderer.transform.TransformPoint(rendererPoint));
                    if (!hasBounds)
                    {
                        combined = new Bounds(rootPoint, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(rootPoint);
                    }
                }
            }
        }
    }

    public static void IgnorePlayerCollisions(GameObject droppedWeapon)
    {
        if (!droppedWeapon)
        {
            return;
        }

        Collider[] weaponColliders = droppedWeapon.GetComponentsInChildren<Collider>(true);
        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int actorIndex = 0; actorIndex < actors.Count; actorIndex++)
        {
            CharacterHealth health = actors[actorIndex];
            if (!health || health.gameObject.scene != droppedWeapon.scene)
            {
                continue;
            }

            Collider[] characterColliders = health.GetComponentsInChildren<Collider>(true);
            for (int weaponIndex = 0; weaponIndex < weaponColliders.Length; weaponIndex++)
            {
                Collider weaponCollider = weaponColliders[weaponIndex];
                if (!weaponCollider)
                {
                    continue;
                }

                for (int characterIndex = 0;
                    characterIndex < characterColliders.Length;
                    characterIndex++)
                {
                    Collider characterCollider = characterColliders[characterIndex];
                    if (characterCollider)
                    {
                        Physics.IgnoreCollision(weaponCollider, characterCollider, true);
                    }
                }
            }
        }
    }

    private static bool IsWeaponModelRenderer(Renderer renderer, Transform root)
    {
        if (!renderer || !renderer.enabled)
        {
            return false;
        }
        for (Transform current = renderer.transform; current && current != root; current = current.parent)
        {
            if (!current.gameObject.activeSelf) return false;
        }

        return renderer is MeshRenderer || renderer is SkinnedMeshRenderer;
    }

    public static Task<DroppedWeaponEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        WorldDropPlacement placement,
        bool publishImmediately = true)
    {
        return CreateFromResourceAsync(weaponResourceId, magazineAmmo, reserveAmmo,
            placement, publishImmediately, null);
    }

    public static async Task<DroppedWeaponEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        Vector3 position,
        Quaternion rotation,
        Vector3 impulse)
    {
        return await CreateFromResourceAsync(weaponResourceId, magazineAmmo,
            reserveAmmo, WorldDropPlacement.Throw(position, rotation,
                Vector3.zero, impulse));
    }

    public static async Task<DroppedWeaponEntity> CreateFromResourceAsync(
        string weaponResourceId,
        int magazineAmmo,
        int reserveAmmo,
        WorldDropPlacement placement,
        bool publishImmediately,
        Component owner)
    {
        if (string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return null;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        GameObject modelPrefab = null;
        string modelResourceId = string.Empty;
        try
        {
            weaponData = await GameplaySimulation.AwaitAsync(owner,
                resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId), "dropped_weapon.data",
                abandoned =>
                {
                    if (abandoned) resources.Release<WeaponDefinitionSO>(weaponResourceId);
                });
            if (!weaponData)
            {
                return null;
            }

            modelResourceId = weaponData.Resources.WorldModelPrefabResourceId;
            modelPrefab = await GameplaySimulation.AwaitAsync(owner,
                resources.LoadAsync<GameObject>(modelResourceId), "dropped_weapon.model",
                abandoned =>
                {
                    if (abandoned) resources.Release<GameObject>(modelResourceId);
                });
            if (!modelPrefab)
            {
                return null;
            }

            Quaternion modelRotation = placement.Rotation * weaponData.Ik.WeaponRotationOffset;
            return CreateFromModel(
                modelPrefab,
                weaponResourceId,
                magazineAmmo,
                reserveAmmo,
                placement.Position,
                modelRotation,
                placement.Velocity,
                publishImmediately,
                owner);
        }
        finally
        {
            if (modelPrefab && !string.IsNullOrWhiteSpace(modelResourceId))
            {
                resources.Release<GameObject>(modelResourceId);
            }
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }
}
