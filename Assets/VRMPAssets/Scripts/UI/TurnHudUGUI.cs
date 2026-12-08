using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

namespace XRMultiplayer
{
    /// <summary>
    /// Binds a uGUI turn HUD (canvas with TMP label, hint and End Turn button)
    /// to <see cref="TurnManager"/>. Camera placement is handled by
    /// <see cref="CameraFollowHud"/> (notification-style follow, no reparenting).
    /// </summary>
    public class TurnHudUGUI : MonoBehaviour
    {
        [Header("References (wired by builder)")]
        public TMP_Text turnLabel;
        public GameObject hintRoot;
        public Button endTurnButton;

        [Header("Input")]
        [Tooltip("Action that ends the local player's turn (e.g. keyboard E / right controller primary button).")]
        public InputActionReference endTurnAction;

        [Header("Personal HUD")]
        [Tooltip("If true, a CameraFollowHud component keeps this HUD in front of the local camera. " +
                 "Placement itself is handled by CameraFollowHud (no reparenting).")]
        public bool followCamera = true;

        [Tooltip("If true, the whole HUD is only visible during the local player's turn.")]
        public bool showOnlyOnLocalTurn = true;

        [Tooltip("If true, the EndTurn input action is handled by this HUD. " +
                 "Should be enabled on only ONE HUD per player, otherwise every press is sent twice.")]
        public bool handleEndTurnInput = true;

        GameObject m_Panel;

        void Awake()
        {
            var panel = transform.Find("HudPanel");
            m_Panel = panel != null ? panel.gameObject : gameObject;
        }

        void OnEnable()
        {
            if (endTurnButton != null)
                endTurnButton.onClick.AddListener(OnEndTurnClicked);

            if (endTurnAction != null && handleEndTurnInput)
            {
                endTurnAction.action.Enable();
                endTurnAction.action.performed += OnEndTurnAction;
            }

            Refresh();
        }

        void OnDisable()
        {
            if (endTurnButton != null)
                endTurnButton.onClick.RemoveListener(OnEndTurnClicked);

            if (endTurnAction != null && handleEndTurnInput)
                endTurnAction.action.performed -= OnEndTurnAction;
        }

        void OnDestroy()
        {
            if (endTurnAction != null && handleEndTurnInput)
            {
                endTurnAction.action.performed -= OnEndTurnAction;
                endTurnAction.action.Disable();
            }
        }

        void OnEndTurnAction(InputAction.CallbackContext ctx) => EndTurn();

        void Update() => Refresh();

        void Refresh()
        {
            var tm = TurnManager.Instance;
            if (tm == null || tm.PlayerCount == 0)
            {
                if (turnLabel != null)
                    turnLabel.text = tm == null ? "Ход: —" : "Ожидание игроков…";
                ApplyVisibility(false);
                return;
            }

            string name = tm.GetPlayerName(tm.CurrentTurnClientId);
            if (turnLabel != null)
                turnLabel.text = $"Ход: {name}";

            bool localTurn = tm.IsLocalTurn;
            ApplyVisibility(!showOnlyOnLocalTurn || localTurn);

            if (hintRoot != null)
                hintRoot.SetActive(localTurn);
            if (endTurnButton != null)
                endTurnButton.gameObject.SetActive(localTurn);
        }

        void ApplyVisibility(bool visible)
        {
            if (m_Panel != null && m_Panel.activeSelf != visible)
                m_Panel.SetActive(visible);
        }

        void EndTurn()
        {
            Debug.Log($"[TurnHudUGUI] End Turn requested (localTurn={TurnManager.Instance?.IsLocalTurn})");

            // Auto-production: if enabled and unused this turn, produce now
            // before the turn is passed on.
            var localPlayer = XRINetworkPlayer.LocalPlayer;
            var playerState = localPlayer != null ? localPlayer.GetComponent<PlayerState>() : null;
            playerState?.OnEndTurnRequested();

            TurnManager.Instance?.EndTurn();
        }

        void OnEndTurnClicked() => EndTurn();
    }
}
