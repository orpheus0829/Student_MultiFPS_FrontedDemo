using UnityEngine;
using UnityEngine.Playables;

public sealed class FirstPersonCameraEffectBehaviour : PlayableBehaviour
{
    public FirstPersonCameraEffectClip Clip { get; set; }

    public void Evaluate(Playable playable, out Vector3 position, out Vector3 rotation)
    {
        position = Vector3.zero;
        rotation = Vector3.zero;
        if (!Clip)
        {
            return;
        }
        Clip.Evaluate(playable.GetTime(), playable.GetDuration(),
            out position, out rotation);
    }
}
