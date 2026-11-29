using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[DisplayName("第一人称镜头效果轨")]
[TrackColor(0.35f, 0.72f, 0.92f)]
[TrackBindingType(typeof(Transform))]
[TrackClipType(typeof(FirstPersonCameraEffectClip))]
public sealed class FirstPersonCameraEffectTrack : TrackAsset
{
    public override void GatherProperties(PlayableDirector director,
        IPropertyCollector driver)
    {
        base.GatherProperties(director, driver);
        Transform target = director.GetGenericBinding(this) as Transform;
        if (!target)
        {
            return;
        }

        driver.AddFromName<Transform>(target.gameObject, "m_LocalPosition.x");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalPosition.y");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalPosition.z");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalRotation.x");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalRotation.y");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalRotation.z");
        driver.AddFromName<Transform>(target.gameObject, "m_LocalRotation.w");
    }

    public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go,
        int inputCount)
    {
        ScriptPlayable<FirstPersonCameraEffectMixer> mixer =
            ScriptPlayable<FirstPersonCameraEffectMixer>.Create(graph, inputCount);
        mixer.GetBehaviour().SetClips(GetClips());
        return mixer;
    }
}
