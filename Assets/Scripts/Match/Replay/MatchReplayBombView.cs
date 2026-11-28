using UnityEngine;

[DisallowMultipleComponent]
public sealed class MatchReplayBombView : MonoBehaviour
{
    [Header("历史炸弹表现")]
    [SerializeField] private BombDefuseWireView _defuseWires;

    private int _defuserSlot = -1;
    private Animator _defuserAnimator;

    public void Apply(
        MatchReplayBombFrame current,
        MatchReplayBombFrame next,
        float blend,
        bool isSelected,
        bool isFirstPerson,
        Animator defuserAnimator,
        Transform defuserRoot)
    {
        bool visible = current != null && current.Exists &&
            current.State != BombEntityState.Defused &&
            current.State != BombEntityState.Exploded &&
            (current.State != BombEntityState.Carried || isSelected);
        if (gameObject.activeSelf != visible)
        {
            gameObject.SetActive(visible);
        }
        if (!visible)
        {
            _defuserSlot = -1;
            _defuserAnimator = null;
            return;
        }

        bool interpolate = next != null && next.Exists &&
            next.State == current.State &&
            next.CarrierSlot == current.CarrierSlot;
        transform.SetPositionAndRotation(
            interpolate ? Vector3.Lerp(current.Position, next.Position, blend) : current.Position,
            interpolate ? Quaternion.Slerp(current.Rotation, next.Rotation, blend) : current.Rotation);
        transform.localScale = current.Scale;
        SetLayerRecursively(transform, isFirstPerson ? 9 :
            current.State == BombEntityState.Carried ? 8 : 0);

        if (!_defuseWires || current.DefuserSlot == _defuserSlot &&
            defuserAnimator == _defuserAnimator)
        {
            return;
        }

        _defuserSlot = current.DefuserSlot;
        _defuserAnimator = defuserAnimator;
        Transform leftHand = null;
        Transform rightHand = null;
        if (defuserAnimator && defuserAnimator.isHuman)
        {
            leftHand = defuserAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = defuserAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        }
        _defuseWires.SetReplayHands(defuserRoot, leftHand, rightHand);
    }

    public void Hide()
    {
        _defuserSlot = -1;
        _defuserAnimator = null;
        if (_defuseWires)
        {
            _defuseWires.SetReplayHands(null, null, null);
        }
        gameObject.SetActive(false);
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
