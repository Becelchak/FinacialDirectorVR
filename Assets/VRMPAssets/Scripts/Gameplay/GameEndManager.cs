using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// Host-authoritative game-end detection. A "round" is one full cycle of
    /// turns (<see cref="TurnManager.CurrentTurnIndex"/> / player count), so the
    /// same round number applies to every player regardless of seat order.
    /// When a player reaches <see cref="PlayerState.MaxProductionLevel"/> their
    /// client id is recorded as a pending winner for the current round; when
    /// the round ends the pending winner with the most money takes it
    /// (money is read at round end, so trades after reaching max level count).
    /// Equal money → draw (<see cref="WinnerClientId"/> = -1).
    /// Result is replicated via NetworkVariables for the results window.
    /// </summary>
    public class GameEndManager : NetworkBehaviour
    {
        public const long DrawResult = -1;

        public static GameEndManager Instance { get; private set; }

        readonly NetworkVariable<bool> m_GameOver = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Winning client id, or <see cref="DrawResult"/> for a draw.</summary>
        readonly NetworkVariable<long> m_WinnerClientId = new(DrawResult,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Round (0-based full turn cycle) in which the game ended.</summary>
        readonly NetworkVariable<int> m_WinningRound = new(-1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Raised on every client when the game-over state flips.</summary>
        public event System.Action OnGameOverChanged;

        /// <summary>True once a winner (or draw) has been decided.</summary>
        public bool GameOver => m_GameOver.Value;
        public long WinnerClientId => m_WinnerClientId.Value;
        public int WinningRound => m_WinningRound.Value;

        readonly HashSet<ulong> m_PendingWinners = new HashSet<ulong>();
        int m_LastRound = -1;
        float m_NextPollTime;
        const float PollInterval = 0.25f;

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
            // Clients may receive the NetworkVariable updates in separate
            // messages — raise the event on every result field so views that
            // fired early on GameOver re-render once the winner arrives.
            m_GameOver.OnValueChanged += (_, __) => OnGameOverChanged?.Invoke();
            m_WinnerClientId.OnValueChanged += (_, __) => OnGameOverChanged?.Invoke();
            m_WinningRound.OnValueChanged += (_, __) => OnGameOverChanged?.Invoke();
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner || m_GameOver.Value)
                return;
            if (Time.time < m_NextPollTime)
                return;
            m_NextPollTime = Time.time + PollInterval;

            var tm = TurnManager.Instance;
            if (tm == null)
                return;

            int playerCount = Mathf.Max(1, tm.PlayerCount);
            // m_TurnIndex wraps modulo player count — use the monotonic counter.
            int round = tm.TurnCount / playerCount;

            // Round boundary: resolve pending winners from the finished round.
            if (m_LastRound >= 0 && round > m_LastRound && m_PendingWinners.Count > 0)
                ResolveWinners(round - 1);

            if (round != m_LastRound)
            {
                m_PendingWinners.Clear();
                m_LastRound = round;
            }

            if (m_GameOver.Value)
                return;

            // Scan for players who reached the max level this round.
            var gm = XRINetworkGameManager.Instance;
            if (gm == null)
                return;
            foreach (var clientId in tm.GetOrderedClientIds())
            {
                if (m_PendingWinners.Contains(clientId))
                    continue;
                if (gm.TryGetPlayerByID(clientId, out XRINetworkPlayer player) &&
                    player != null)
                {
                    var ps = player.GetComponent<PlayerState>();
                    if (ps != null && ps.TrackLevel >= PlayerState.MaxProductionLevel)
                    {
                        m_PendingWinners.Add(clientId);
                        Debug.Log($"[GameEndManager] Client {clientId} reached max level " +
                                  $"in round {round} — pending winner.");
                    }
                }
            }
        }

        /// <summary>Pick the pending winner with the most money; equal money is a draw.</summary>
        void ResolveWinners(int round)
        {
            ulong bestId = 0;
            int bestMoney = int.MinValue;
            bool tie = false;
            var gm = XRINetworkGameManager.Instance;

            foreach (var clientId in m_PendingWinners)
            {
                if (gm == null ||
                    !gm.TryGetPlayerByID(clientId, out XRINetworkPlayer player) ||
                    player == null)
                {
                    Debug.LogWarning($"[GameEndManager] Pending winner {clientId}: player not found — skipped.");
                    continue;
                }
                var ps = player.GetComponent<PlayerState>();
                if (ps == null)
                {
                    Debug.LogWarning($"[GameEndManager] Pending winner {clientId}: no PlayerState — skipped.");
                    continue;
                }

                Debug.Log($"[GameEndManager] Candidate {clientId}: money={ps.Money}");
                if (ps.Money > bestMoney)
                {
                    bestMoney = ps.Money;
                    bestId = clientId;
                    tie = false;
                }
                else if (ps.Money == bestMoney)
                {
                    tie = true;
                }
            }

            m_PendingWinners.Clear();
            // Set the result fields BEFORE flipping GameOver — the change
            // callback fires synchronously and clients must read a valid winner.
            m_WinningRound.Value = round;
            m_WinnerClientId.Value = tie ? DrawResult : (long)bestId;
            m_GameOver.Value = true;

            Debug.Log($"[GameEndManager] GAME OVER — round {round}, " +
                      $"winner {(tie ? "DRAW" : bestId.ToString())} " +
                      $"(money {bestMoney}).");
        }

        /// <summary>Player states of all connected clients (for the results window).</summary>
        public List<PlayerState> GetPlayerStates()
        {
            var result = new List<PlayerState>();
            var gm = XRINetworkGameManager.Instance;
            var tm = TurnManager.Instance;
            if (gm == null || tm == null)
                return result;
            foreach (var clientId in tm.GetOrderedClientIds())
            {
                if (gm.TryGetPlayerByID(clientId, out XRINetworkPlayer player) &&
                    player != null)
                {
                    var ps = player.GetComponent<PlayerState>();
                    if (ps != null)
                        result.Add(ps);
                }
            }
            return result;
        }
    }
}
