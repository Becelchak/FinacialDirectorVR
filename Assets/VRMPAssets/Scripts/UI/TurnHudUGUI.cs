using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

namespace XRMultiplayer
{
    /// <summary>
    /// Binds a uGUI turn HUD (canvas with TMP label, hint and End Turn button)
    /// to <see cref="TurnManager"/>. When <see cref="followCamera"/> is set,
    /// the HUD is re-parented under the main camera at <see cref="localOffset"/>.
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
        [Tooltip("If true, this HUD follows the local player's camera.")]
        public bool followCamera = true;

        [Tooltip("Local offset from the camera when followCamera is enabled. Default: to the left of the view.")]
        public Vector3 localOffset = new Vector3(-0.55f, -0.12f, 0.75f);

        [Tooltip("If true, the whole HUD is only visible during the local player's turn.")]
        public bool showOnlyOnLocalTurn = true;

        [Tooltip("If true, the EndTurn input action is handled by this HUD. " +
                 "Should be enabled on only ONE HUD per player, otherwise every press is sent twice.")]
        public bool handleEndTurnInput = true;

        GameObject m_Panel;

        void Awake()
        {
            if (followCamera && Camera.main != null)
            {
                transform.SetParent(Camera.main.transform, false);
                transform.localPosition = localOffset;
                transform.localRotation = Quaternion.identity;
            }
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
            TurnManager.Instance?.EndTurn();
        }

        void OnEndTurnClicked() => EndTurn();
    }
}
