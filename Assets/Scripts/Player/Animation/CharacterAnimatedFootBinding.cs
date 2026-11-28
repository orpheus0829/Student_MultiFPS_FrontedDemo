using UnityEngine;

public static class CharacterAnimatedFootBinding
{
    public static void Bind(Animator animator)
    {
        if (!animator || !animator.isHuman)
        {
            return;
        }

        BindToe(animator, "つま先.L", HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
        BindToe(animator, "つま先.R", HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
    }

    private static void BindToe(
        Animator animator, string toeName, HumanBodyBones footBone, HumanBodyBones toeBone)
    {
        // 已由 Humanoid 映射的脚趾交给 Animator；只修正源模型中未驱动的蒙皮脚趾。
        if (animator.GetBoneTransform(toeBone))
        {
            return;
        }

        Transform animatedFoot = animator.GetBoneTransform(footBone);
        if (!animatedFoot)
        {
            return;
        }

        Transform[] bones = animator.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < bones.Length; i++)
        {
            Transform toe = bones[i];
            if (toe.name != toeName || toe.IsChildOf(animatedFoot) ||
                animatedFoot.IsChildOf(toe))
            {
                continue;
            }

            // 只改当前实例的层级，保持世界姿势和 FBX/网格/原始 Prefab 不变。
            toe.SetParent(animatedFoot, true);
        }
    }
}
