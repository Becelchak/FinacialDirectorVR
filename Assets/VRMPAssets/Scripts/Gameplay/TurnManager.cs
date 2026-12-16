using UnityEngine;
using Unity.Netcode;
using System;
using System.Collections.Generic;
using System.Linq;

namespace XRMultiplayer
{
    /// <summary>
    /// Host-authoritative turn manager. Players take turns in seat order
    /// (connected client ids sorted ascending — the same order used for seat assignment).
    /// Only the player whose turn it is may call <see cref="EndTurn"/>.
    /// </summary>
    public class TurnManager : NetworkBehaviour
    {
        public static TurnManager Instance { get; private set; }

        readonly NetworkVariable<int> m_TurnIndex = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Absolute number of completed turns — never wraps, unlike <see cref="m_TurnIndex"/>.</summary>
        readonly NetworkVariable<int> m_TurnCount = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Raised on every client when the current turn changes.</summary>
        public event Action OnTurnChanged;

        /// <summary>Index of the current turn inside <see cref="GetOrderedClientIds"/>.</summary>
        public int CurrentTurnIndex => m_TurnIndex.Value;

        /// <summary>Absolute count of turns taken so far (monotonic, never wraps).</summary>
        public int TurnCount => m_TurnCount.Value;

        /// <summary>Client id of the player whose turn it is.</summary>
        public ulong CurrentTurnClientId
        {
            get
            {
                var ids = GetOrderedClientIds();
                if (ids.Count == 0) return 0;
                return ids[m_TurnIndex.Value % ids.Count];
            }
        }

        /// <summary>True when it is the local player's turn.</summary>
        public bool IsLocalTurn =>
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient &&
            XRINetworkGameManager.LocalId == CurrentTurnClientId;

        /// <summary>Number of connected players.</summary>
        public int PlayerCount => GetOrderedClientIds().Count;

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
            m_TurnIndex.OnValueChanged += OnTurnIndexChanged;
            if (IsServer)
                m_TurnIndex.Value = 0;
            OnTurnChanged?.Invoke();
        }

        void OnTurnIndexChanged(int oldValue, int newValue) => OnTurnChanged?.Invoke();

        /// <summary>Connected client ids sorted ascending — matches seat assignment order.</summary>
        public List<ulong> GetOrderedClientIds()
        {
            if (NetworkManager.Singleton == null)
                return new List<ulong>();
            return NetworkManager.Singleton.ConnectedClients.Keys.OrderBy(id => id).ToList();
        }

        /// <summary>Display name of a player, or a fallback.</summary>
        public string GetPlayerName(ulong clientId)
        {
            if (XRINetworkGameManager.Instance != null &&
                XRINetworkGameManager.Instance.TryGetPlayerByID(clientId, out XRINetworkPlayer player))
                return player.playerName;
            return $"Player {clientId}";
        }

        /// <summary>Ends the local player's turn. No-op if it isn't their turn.</summary>
        public void EndTurn()
        {
            Debug.Log($"[TurnManager] EndTurn called: IsLocalTurn={IsLocalTurn}, " +
                      $"LocalId={XRINetworkGameManager.LocalId}, CurrentTurn={CurrentTurnClientId}, " +
                      $"TurnIndex={m_TurnIndex.Value}, IsServer={IsServer}, IsOwner={IsOwner}, IsSpawned={IsSpawned}");
            if (!IsLocalTurn) return;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver) return;
            RequestNextTurnRpc(m_TurnIndex.Value);
        }

        /// <summary>
        /// Request the host to advance the turn. Routed to the session owner.
        /// Carries the turn index the caller saw, so duplicate requests for the
        /// same turn (double button/action handlers) are ignored by the server.
        /// </summary>
        [Rpc(SendTo.Owner)]
        void RequestNextTurnRpc(int turnIndex)
        {
            Debug.Log($"[TurnManager] RequestNextTurnRpc: turnIndex={turnIndex}, current={m_TurnIndex.Value}, " +
                      $"IsServer={IsServer}, IsOwner={IsOwner}, IsSpawned={IsSpawned}, sender={NetworkManager.Singleton?.LocalClientId}");
            if (!IsServer) return;
            if (turnIndex != m_TurnIndex.Value) return;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver) return;
            var ids = GetOrderedClientIds();
            if (ids.Count == 0) return;
            m_TurnIndex.Value = (m_TurnIndex.Value + 1) % ids.Count;
            m_TurnCount.Value += 1;
            Debug.Log($"[TurnManager] Turn advanced to index {m_TurnIndex.Value} (client {CurrentTurnClientId})");
        }

        /// <summary>Forces the turn index (debug / host only).</summary>
        public void SetTurnIndex(int index)
        {
            if (!IsServer) return;
            m_TurnIndex.Value = index;
        }
    }
}
