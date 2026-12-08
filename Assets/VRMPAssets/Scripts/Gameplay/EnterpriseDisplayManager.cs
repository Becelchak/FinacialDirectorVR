using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// Scene-level spawner for <see cref="EnterpriseDisplay"/> objects — one
    /// per connected player, owned by that player, positioned at their seat.
    /// Runs only on the session owner (host); clients receive the spawned
    /// objects through normal NGO replication. Displays are removed when a
    /// player leaves.
    /// </summary>
    public class EnterpriseDisplayManager : NetworkBehaviour
    {
        public static EnterpriseDisplayManager Instance { get; private set; }

        [Header("Prefab")]
        [SerializeField] GameObject m_DisplayPrefab;

        readonly Dictionary<ulong, NetworkObject> m_Displays = new Dictionary<ulong, NetworkObject>();
        XRINetworkGameManager m_GameManager;

        void Awake()
        {
            Instance = this;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (m_GameManager == null)
                m_GameManager = XRINetworkGameManager.Instance;

            if (m_GameManager != null)
            {
                m_GameManager.OnPlayerStateChanged += OnPlayerStateChanged;
                // Catch up players that joined before this object spawned.
                if (NetworkManager.Singleton != null)
                {
                    foreach (var clientId in NetworkManager.Singleton.ConnectedClients.Keys)
                        TrySpawnDisplay(clientId);
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (m_GameManager != null)
                m_GameManager.OnPlayerStateChanged -= OnPlayerStateChanged;
            base.OnNetworkDespawn();
        }

        void OnPlayerStateChanged(ulong playerId, bool joined)
        {
            if (joined)
                TrySpawnDisplay(playerId);
            else
                RemoveDisplay(playerId);
        }

        /// <summary>Spawn the enterprise display for a player. Session-owner only.</summary>
        void TrySpawnDisplay(ulong clientId)
        {
            if (!IsSpawned || !IsOwner)
                return;
            if (m_DisplayPrefab == null)
            {
                Debug.LogWarning("[EnterpriseDisplayManager] Display prefab not assigned.");
                return;
            }
            if (m_Displays.ContainsKey(clientId))
                return;

            var go = Instantiate(m_DisplayPrefab);
            var netObj = go.GetComponent<NetworkObject>();
            if (netObj == null)
            {
                Debug.LogError("[EnterpriseDisplayManager] Prefab has no NetworkObject” destroyed.");
                Destroy(go);
                return;
            }

            netObj.SpawnWithOwnership(clientId);
            m_Displays[clientId] = netObj;
            go.transform.position = Vector3.zero;
            Debug.Log($"[EnterpriseDisplayManager] Spawned display for client {clientId}");
        }

        void RemoveDisplay(ulong clientId)
        {
            if (!m_Displays.TryGetValue(clientId, out var netObj))
                return;
            m_Displays.Remove(clientId);
            if (netObj != null && netObj.IsSpawned)
                netObj.Despawn();
        }
    }
}
