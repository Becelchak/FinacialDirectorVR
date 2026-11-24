using UnityEngine;
using Unity.Netcode;
using System.Linq;

namespace XRMultiplayer
{
    /// <summary>
    /// Assigns each connected player a fixed seat around the game table.
    /// Seats are generated on a circle around <see cref="m_TableCenter"/>; players are
    /// assigned seats in join order (sorted by client id), up to <see cref="m_SeatCount"/> seats.
    /// </summary>
    public class PlayerSeatManager : MonoBehaviour
    {
        public static PlayerSeatManager Instance { get; private set; }

        [Header("Table Layout")]
        [SerializeField, Tooltip("World position of the table center (used as seat circle center).")]
        Vector3 m_TableCenter = new Vector3(5.27f, 0f, 8.61f);

        [SerializeField, Tooltip("Distance from table center to each seat.")]
        float m_SeatRadius = 3.0f;

        [SerializeField, Range(2, 8), Tooltip("Number of seats around the table.")]
        int m_SeatCount = 8;

        [SerializeField, Tooltip("Height of the floor the players stand/sit on.")]
        float m_GroundHeight = 0f;

        /// <summary>Number of configured seats.</summary>
        public int SeatCount => m_SeatCount;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Returns the world pose of the seat with the given index. The seat is positioned
        /// on the seat circle and rotated to face the table center.
        /// </summary>
        public Pose GetSeatPose(int index)
        {
            index = ((index % m_SeatCount) + m_SeatCount) % m_SeatCount;
            float angle = index * (360f / m_SeatCount);
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * m_SeatRadius;
            Vector3 position = m_TableCenter + offset;
            position.y = m_GroundHeight;

            Vector3 forward = m_TableCenter - position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.back;
            Quaternion rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            return new Pose(position, rotation);
        }

        /// <summary>
        /// Returns the seat index for a client. Seats are assigned in join order:
        /// connected client ids are sorted ascending and the player's rank is its seat.
        /// </summary>
        public int GetSeatIndexForClient(ulong clientId)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
                return (int)clientId % m_SeatCount;

            var sortedIds = NetworkManager.Singleton.ConnectedClients.Keys.OrderBy(id => id).ToList();
            int rank = sortedIds.IndexOf(clientId);
            if (rank < 0)
                rank = (int)clientId % m_SeatCount;
            return rank % m_SeatCount;
        }
    }
}
