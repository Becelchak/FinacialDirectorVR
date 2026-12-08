using UnityEngine;

namespace XRMultiplayer
{
    /// <summary>
    /// Camera-follow placement for personal world-space HUD canvases.
    /// Same technique as <see cref="PlayerHudNotification"/>: the object stays
    /// unparented (no transform-hierarchy tricks that can break networking),
    /// each frame it copies the camera position, applies a yaw-locked offset
    /// and smoothly rotates to face the camera's forward direction.
    /// Pitch/roll locking keeps the panel level and readable — it does not
    /// tilt or jitter with head motion.
    /// </summary>
    public class CameraFollowHud : MonoBehaviour
    {
        [Header("Placement")]
        [Tooltip("Offset from the camera in yaw-locked camera space " +
                 "(x = right, y = up, z = forward).")]
        [SerializeField] Vector3 m_LocalOffset = new Vector3(-0.55f, -0.12f, 0.75f);

        [Tooltip("Rotation follow speed (slerp factor per second).")]
        [SerializeField] float m_FollowSpeed = 8f;

        [Tooltip("Keep the panel upright — ignore camera pitch.")]
        [SerializeField] bool m_LockPitch = true;

        [Tooltip("Keep the panel upright — ignore camera roll.")]
        [SerializeField] bool m_LockRoll = true;

        Camera m_Camera;
        Transform m_Transform;

        void Start()
        {
            m_Camera = Camera.main;
            m_Transform = transform;
        }

        void LateUpdate()
        {
            if (m_Camera == null)
            {
                m_Camera = Camera.main;
                if (m_Camera == null)
                    return;
            }

            var camT = m_Camera.transform;

            // Yaw-only rotation: the offset stays put relative to where the
            // player looks horizontally, regardless of head pitch.
            Vector3 flatFwd = camT.forward;
            flatFwd.y = 0f;
            Quaternion yawRot = flatFwd.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(flatFwd.normalized)
                : Quaternion.identity;

            m_Transform.position = camT.position + yawRot * m_LocalOffset;

            // Panel faces away from the viewer along camera forward
            // (uGUI readable side is local -Z).
            Quaternion lookRot = Quaternion.LookRotation(camT.forward);
            Vector3 euler = lookRot.eulerAngles;
            if (m_LockPitch) euler.x = 0f;
            if (m_LockRoll) euler.z = 0f;
            lookRot = Quaternion.Euler(euler);

            m_Transform.rotation = Quaternion.Slerp(
                m_Transform.rotation, lookRot, Time.deltaTime * m_FollowSpeed);
        }
    }
}
