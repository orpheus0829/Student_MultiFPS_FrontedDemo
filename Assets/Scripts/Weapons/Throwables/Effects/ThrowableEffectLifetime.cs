using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class ThrowableEffectLifetime : MonoBehaviour
{
    private float _expiresAt;
    private bool _initialized;
    private bool _returnToPool;

    public static ThrowableEffectLifetime Attach(GameObject instance, float duration,
        Component owner = null, string channel = "throwable_effect", bool returnToPool = false)
    {
        if (!instance)
        {
            return null;
        }

        ThrowableEffectLifetime lifetime = instance.GetComponent<ThrowableEffectLifetime>();
        if (!lifetime)
        {
            lifetime = instance.AddComponent<ThrowableEffectLifetime>();
        }
        lifetime.Initialize(duration, owner, channel, returnToPool);
        return lifetime;
    }

    public void Initialize(float duration, Component owner = null,
        string channel = "throwable_effect", bool returnToPool = false)
    {
        _expiresAt = Time.time + Mathf.Max(0.01f, duration);
        _initialized = true;
        _returnToPool = returnToPool;
        if (!owner)
        {
            return;
        }

        Scene ownerScene = GameplaySimulation.GetScene(owner);
        if (ownerScene.IsValid() && gameObject.scene != ownerScene)
        {
            SceneManager.MoveGameObjectToScene(gameObject, ownerScene);
        }
        GameplaySimulation.RegisterSpawn(owner, gameObject, channel);
    }

    public void SetDuration(float duration)
    {
        _expiresAt = Time.time + Mathf.Max(0.01f, duration);
        _initialized = true;
    }

    public void Expire()
    {
        if (this)
        {
            ReleaseObject();
        }
    }

    private void Update()
    {
        if (_initialized && Time.time >= _expiresAt)
        {
            ReleaseObject();
        }
    }

    private void ReleaseObject()
    {
        _initialized = false;
        if (_returnToPool && ObjectPool.instance)
        {
            ObjectPool.instance.Despawn(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
