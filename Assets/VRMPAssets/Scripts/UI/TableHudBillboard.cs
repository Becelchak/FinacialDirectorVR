using UnityEngine;

namespace XRMultiplayer
{
    /// <summary>
    /// Rotates a shared world-space panel so it faces the player whose turn it is.
    /// Attach to the table-center turn display.
    /// </summary>
    public class TableHudBillboard : MonoBehaviour
    {
        [SerializeField, Tooltip("Degrees per second-ish smoothing factor for rotation.")]
        float m_RotationSpeed = 4f;

        [SerializeField, Tooltip("Height above the seat floor used as the look-at point.")]
        float m_EyeHeight = 1.4f;

        void Update()
        {
            transform.Rotate(0f, m_RotationSpeed * Time.deltaTime, 0f, Space.Self);
        }
    }
}
