using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;

namespace XRMultiplayer
{
    /// <summary>
    /// Binds the UI Toolkit turn HUD (<c>TurnHud.uxml</c>) to <see cref="TurnManager"/>.
    /// Shows whose turn it is and an "End Turn" button on the local player's turn.
    /// When <see cref="followCamera"/> is set, the document is re-parented to the main
    /// camera at <see cref="m_LocalOffset"/> so it acts as a personal HUD.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class TurnHudController : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Action that ends the local player's turn (e.g. keyboard E / right controller primary button).")]
        public InputActionReference endTurnAction;

        [Header("Personal HUD")]
        [Tooltip("If true, this HUD follows the local player's camera.")]
        public bool followCamera = true;

        [Tooltip("If true, the EndTurn input action is handled by this HUD. " +
                 "Should be enabled on only ONE HUD per player, otherwise every press is sent twice.")]
        public bool handleEndTurnInput = true;

        [Tooltip("Local offset from the camera when followCamera is enabled.")]
        public Vector3 m_LocalOffset = new Vector3(0f, -0.12f, 0.7f);

        UIDocument m_Document;
        Label m_TurnLabel;
        Label m_TurnHint;
        Button m_EndTurnButton;

        void Awake()
        {
            if (followCamera && Camera.main != null)
            {
                transform.SetParent(Camera.main.transform, false);
                transform.localPosition = m_LocalOffset;
                transform.localRotation = Quaternion.identity;
            }
        }

        void OnEnable()
        {
            m_Document = GetComponent<UIDocument>();
            var root = m_Document.rootVisualElement;
            m_TurnLabel = root.Q<Label>("turn-label");
            m_TurnHint = root.Q<Label>("turn-hint");
            m_EndTurnButton = root.Q<Button>("end-turn-button");

            if (m_EndTurnButton != null)
                m_EndTurnButton.clicked += OnEndTurnClicked;

            if (endTurnAction != null && handleEndTurnInput)
            {
                endTurnAction.action.Enable();
                endTurnAction.action.performed += OnEndTurnAction;
            }

            Refresh();
        }

        void OnDisable()
        {
            if (m_EndTurnButton != null)
                m_EndTurnButton.clicked -= OnEndTurnClicked;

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

        void OnEndTurnAction(InputAction.CallbackContext ctx)
        {
            TurnManager.Instance?.EndTurn();
        }

        void Update()
        {
            Refresh();
        }

        void Refresh()
        {
            var tm = TurnManager.Instance;
            if (tm == null || m_TurnLabel == null)
            {
                if (m_TurnLabel != null)
                    m_TurnLabel.text = "Ход: —";
                return;
            }

            if (tm.PlayerCount == 0)
            {
                m_TurnLabel.text = "Ожидание игроков…";
                SetHintVisible(false);
                SetButtonVisible(false);
                return;
            }

            string name = tm.GetPlayerName(tm.CurrentTurnClientId);
            m_TurnLabel.text = $"Ход: {name}";

            bool localTurn = tm.IsLocalTurn;
            SetHintVisible(localTurn);
            SetButtonVisible(localTurn);
        }

        void SetHintVisible(bool visible)
        {
            if (m_TurnHint == null) return;
            m_TurnHint.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
                m_TurnHint.text = "Ваш ход";
        }

        void SetButtonVisible(bool visible)
        {
            if (m_EndTurnButton == null) return;
            m_EndTurnButton.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void OnEndTurnClicked()
        {
            Debug.Log($"[TurnHud] End Turn button clicked (localTurn={TurnManager.Instance?.IsLocalTurn})");
            TurnManager.Instance?.EndTurn();
        }
    }
}
