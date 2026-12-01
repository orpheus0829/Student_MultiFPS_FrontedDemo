using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class DroppedWeaponPlayModeTests
    {
        [UnityTest]
        public IEnumerator ResourceDropUsesWorldModelRotationAndPickupCollider()
        {
            System.Type droppedType = System.Type.GetType(
                "DroppedWeaponEntity, Assembly-CSharp");
            System.Type interactableType = System.Type.GetType(
                "WorldInteractable, Assembly-CSharp");
            Assert.That(droppedType, Is.Not.Null);
            Assert.That(interactableType, Is.Not.Null);

            MethodInfo createMethod = droppedType.GetMethod(
                "CreateFromResourceAsync", BindingFlags.Public | BindingFlags.Static);
            Assert.That(createMethod, Is.Not.Null);
            Task createTask = createMethod.Invoke(null, new object[]
            {
                "weapon.ak.data", 20, 40, Vector3.up * 10f,
                Quaternion.identity, Vector3.zero
            }) as Task;
            Assert.That(createTask, Is.Not.Null);
            float timeout = Time.realtimeSinceStartup + 15f;
            while (!createTask.IsCompleted && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(createTask.IsCompleted, Is.True, "掉落武器资源加载超时。");
            createTask.GetAwaiter().GetResult();
            PropertyInfo resultProperty = createTask.GetType().GetProperty("Result");
            Assert.That(resultProperty, Is.Not.Null);
            Component dropped = resultProperty.GetValue(createTask) as Component;
            Assert.That(dropped, Is.Not.Null);
            try
            {
                Assert.That(
                    Quaternion.Angle(dropped.transform.rotation, Quaternion.Euler(90f, 0f, 0f)),
                    Is.LessThan(0.1f), "枪械应按现有武器数据横放，不能竖直插地。");

                BoxCollider pickupCollider = dropped.GetComponent<BoxCollider>();
                Assert.That(pickupCollider, Is.Not.Null);
                Assert.That(dropped.GetComponent(interactableType), Is.Not.Null);

                Renderer[] renderers = dropped.GetComponentsInChildren<Renderer>(true);
                bool foundModel = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer renderer = renderers[i];
                    if (!renderer.gameObject.activeInHierarchy || !renderer.enabled ||
                        !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                    {
                        continue;
                    }

                    foundModel = true;
                    Assert.That(pickupCollider.bounds.Intersects(renderer.bounds), Is.True,
                        $"拾取碰撞盒未覆盖模型：{renderer.name}");
                }
                Assert.That(foundModel, Is.True, "掉落实体没有可见枪械模型。");
            }
            finally
            {
                if (dropped)
                {
                    Object.Destroy(dropped.gameObject);
                }
            }
        }
    }
}
