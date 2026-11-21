using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class RoomTeammateNameplateView : MonoBehaviour
{
    [SerializeField, InspectorName("名牌内容根节点")] private RectTransform _contentRoot;
    [SerializeField, InspectorName("姓名文字")] private TMP_Text _nameText;
    [SerializeField, InspectorName("生命填充")] private Image _healthFill;
    [SerializeField, InspectorName("头顶偏移")] private Vector3 _headOffset = new Vector3(0f, 0.28f, 0f);
    [SerializeField, InspectorName("缩放距离范围")] private Vector2 _scaleDistanceRange = new Vector2(2f, 30f);
    [SerializeField, InspectorName("近处整体缩放")] private float _nearScale = 1.15f;
    [SerializeField, InspectorName("远处整体缩放")] private float _farScale = 0.55f;

    private RoomPlayerIdentity _player;
    private Camera _camera;

    public void Bind(RoomPlayerIdentity player, Camera viewCamera)
    {
        _player = player;
        _camera = viewCamera;
        gameObject.SetActive(player && viewCamera);
        RefreshVisuals();
    }

    private void LateUpdate()
    {
        if (!_player || !_camera)
        {
            gameObject.SetActive(false);
            return;
        }

        Vector3 screenPosition = _camera.WorldToScreenPoint(
            ResolveHeadPosition(_player) + _headOffset);
        bool visible = screenPosition.z > 0f &&
            screenPosition.x > -100f && screenPosition.x < Screen.width + 100f &&
            screenPosition.y > -100f && screenPosition.y < Screen.height + 100f;
        if (_contentRoot)
        {
            _contentRoot.gameObject.SetActive(visible);
            if (visible)
            {
                _contentRoot.position = new Vector3(screenPosition.x, screenPosition.y, 0f);
                _contentRoot.rotation = Quaternion.identity;
                float distance = Vector3.Distance(_camera.transform.position, _player.transform.position);
                float t = Mathf.InverseLerp(
                    Mathf.Max(0f, _scaleDistanceRange.x),
                    Mathf.Max(_scaleDistanceRange.x + 0.01f, _scaleDistanceRange.y),
                    distance);
                float uniformScale = Mathf.Lerp(_nearScale, _farScale, t);
                _contentRoot.localScale = Vector3.one * Mathf.Max(0.01f, uniformScale);
            }
        }
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        if (!_player) return;
        if (_nameText)
            _nameText.text = _player.PlayerInfo ? _player.PlayerInfo.PlayerName : "玩家";
        if (_healthFill)
        {
            CharacterHealth health = _player.Health;
            _healthFill.fillAmount = health
                ? health.CurrentHealth / Mathf.Max(1f, health.MaxHealth)
                : 1f;
        }
    }

    private static Vector3 ResolveHeadPosition(RoomPlayerIdentity player)
    {
        Animator animator = player.GetComponentInChildren<Animator>(true);
        if (animator && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head) return head.position;
        }

        Renderer[] renderers = player.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        }
        return player.transform.position + Vector3.up * 1.8f;
    }
}
