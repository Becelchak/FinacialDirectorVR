using UnityEngine;
using Unity.Netcode;
using UnityEngine.UI;

namespace XRMultiplayer
{
    /// <summary>
    /// World-space enterprise display spawned once per player at their seat.
    /// Networked so every client sees all enterprises; owned by the player it
    /// represents. All state comes from that player's <see cref="PlayerState"/> —
    /// this component only handles placement, visibility and refresh dispatch.
    /// Placement is deterministic: seat pose from <see cref="PlayerSeatManager"/>
    /// plus serialized local offsets, computed identically on every client.
    /// </summary>
    public class EnterpriseDisplay : NetworkBehaviour
    {
        [Header("Placement (panel-anchored)")]
        [Tooltip("Panel offset from the seat position, in seat-local space " +
                 "(+Z faces the table, +X is the player's right).")]
        [SerializeField] Vector3 m_PanelOffset = new Vector3(0f, 1f, 0f);

        [Tooltip("Model offset RELATIVE to the panel: panelPos + panelRot * offset. " +
                 "Panel +Z points away from the player (toward the table), so +Z moves " +
                 "the model onto the table in front of the panel.")]
        [SerializeField] Vector3 m_ModelOffsetFromPanel = new Vector3(0f, -0.25f, 1.6f);

        [Tooltip("Extra yaw for the model, degrees (on top of panel rotation).")]
        [SerializeField] float m_ModelYawOffset = 0f;

        [Tooltip("Height used to aim the panel at the player's eyes.")]
        [SerializeField] float m_PanelLookHeight = 1.55f;

        [Header("Visibility")]
        [Tooltip("Highlight/tint the panel while it is the owner's turn (visible to everyone).")]
        [SerializeField] bool m_HighlightOnTurn = true;

        [Tooltip("Dim the panel when it is not the owner's turn.")]
        [SerializeField] bool m_DimWhenInactive = true;

        [SerializeField] Color m_ActiveTint = new Color(1f, 0.95f, 0.6f, 1f);
        [SerializeField] float m_InactiveAlpha = 0.55f;

        [Header("References (auto-found when empty)")]
        [SerializeField] EnterprisePanelView m_PanelView;
        [SerializeField] EnterpriseModelView m_ModelView;
        [SerializeField] Transform m_ModelRoot;
        [SerializeField] Transform m_PanelRoot;

        PlayerState m_State;
        TurnManager m_TurnManager;
        XRINetworkGameManager m_GameManager;
        int m_SeatIndex = -1;
        bool m_Bound;
        Image m_PanelImage;
        Color m_BasePanelColor = Color.white;

        /// <summary>The player state this display represents (null until bound).</summary>
        public PlayerState State => m_State;

        /// <summary>Seat index this display is attached to, -1 until bound.</summary>
        public int SeatIndex => m_SeatIndex;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EnsureReferences();
            SubscribeManagers();
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeManagers();
            base.OnNetworkDespawn();
        }

        void Update()
        {
            // PlayerState/seat assignment may not be ready at spawn — bind lazily.
            if (!m_Bound)
                TryBind();

            // TurnManager may spawn after this object.
            if (m_TurnManager == null)
                m_TurnManager = TurnManager.Instance;

            UpdateTurnVisual();
        }

        void EnsureReferences()
        {
            if (m_ModelRoot == null)
                m_ModelRoot = transform.Find("ModelRoot");
            if (m_PanelRoot == null)
                m_PanelRoot = transform.Find("PanelRoot");

            if (m_PanelView == null && m_PanelRoot != null)
                m_PanelView = m_PanelRoot.GetComponentInChildren<EnterprisePanelView>(true);
            if (m_ModelView == null && m_ModelRoot != null)
                m_ModelView = m_ModelRoot.GetComponentInChildren<EnterpriseModelView>(true);

            // Panel background image for turn tinting.
            if (m_PanelRoot != null)
            {
                var panel = m_PanelRoot.Find("Panel");
                if (panel != null)
                {
                    m_PanelImage = panel.GetComponent<UnityEngine.UI.Image>();
                    if (m_PanelImage != null)
                        m_BasePanelColor = m_PanelImage.color;
                }
            }
        }

        void SubscribeManagers()
        {
            m_GameManager = XRINetworkGameManager.Instance;
        }

        void UnsubscribeManagers()
        {
            if (m_TurnManager != null)
                m_TurnManager.OnTurnChanged -= OnTurnChanged;
        }

        void TryBind()
        {
            if (m_GameManager == null)
            {
                m_GameManager = XRINetworkGameManager.Instance;
                if (m_GameManager == null)
                    return;
            }
            if (PlayerSeatManager.Instance == null)
                return;

            if (!m_GameManager.TryGetPlayerByID(OwnerClientId, out XRINetworkPlayer player) ||
                player == null)
                return;

            m_State = player.GetComponent<PlayerState>();
            if (m_State == null)
                return;

            m_SeatIndex = PlayerSeatManager.Instance.GetSeatIndexForClient(OwnerClientId);
            ApplyPlacement();

            if (m_ModelView != null)
                m_ModelView.Bind(m_State);
            if (m_PanelView != null)
                m_PanelView.Bind(this);

            if (m_TurnManager == null)
            {
                m_TurnManager = TurnManager.Instance;
                if (m_TurnManager != null)
                    m_TurnManager.OnTurnChanged += OnTurnChanged;
            }

            m_Bound = true;
            Debug.Log($"[EnterpriseDisplay] Bound to client {OwnerClientId}, seat {m_SeatIndex}");
        }

        /// <summary>
        /// Places model and panel relative to the owner's seat. Deterministic —
        /// every client computes the same world transforms.
        /// </summary>
        void ApplyPlacement()
        {
            var seat = PlayerSeatManager.Instance.GetSeatPose(m_SeatIndex);

            // Panel first — it defines the anchor frame for the model.
            Vector3 panelPos = Vector3.zero;
            Quaternion panelRot = seat.rotation;
            if (m_PanelRoot != null)
            {
                panelPos = seat.position + seat.rotation * m_PanelOffset;
                Vector3 lookTarget = seat.position + Vector3.up * m_PanelLookHeight;
                // uGUI canvas front face is local -Z (same convention as the
                // camera-attached HUD) — +Z must point AWAY from the viewer.
                Vector3 dir = panelPos - lookTarget;
                panelRot = dir.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(dir.normalized, Vector3.up)
                    : seat.rotation;
                m_PanelRoot.SetPositionAndRotation(panelPos, panelRot);
            }

            // Model rides on the panel frame: panelPos + panelRot * offset —
            // guaranteed to stay synchronized with the panel.
            if (m_ModelRoot != null)
            {
                Vector3 modelPos = panelPos + panelRot * m_ModelOffsetFromPanel;
                Quaternion modelRot = panelRot * Quaternion.Euler(0f, m_ModelYawOffset, 0f);
                m_ModelRoot.SetPositionAndRotation(modelPos, modelRot);
            }

            Debug.Log($"[EnterpriseDisplay] seat={m_SeatIndex} " +
                      $"seatPos={seat.position} panelPos={panelPos} modelPos={(m_ModelRoot != null ? m_ModelRoot.position.ToString() : "-")}");
        }

        void OnTurnChanged() => UpdateTurnVisual();

        void UpdateTurnVisual()
        {
            if (!m_Bound || m_TurnManager == null || m_PanelRoot == null)
                return;

            bool ownerTurn = m_TurnManager.CurrentTurnClientId == OwnerClientId;

            if (m_PanelView != null)
                m_PanelView.SetInteractable(IsOwner && ownerTurn);

            if (m_PanelImage != null)
            {
                if (ownerTurn && m_HighlightOnTurn)
                    m_PanelImage.color = m_ActiveTint;
                else
                    m_PanelImage.color = m_BasePanelColor;
            }

            var cg = m_PanelRoot.GetComponent<CanvasGroup>();
            if (cg == null)
                cg = m_PanelRoot.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = (!ownerTurn && m_DimWhenInactive) ? m_InactiveAlpha : 1f;
        }

    }
}
