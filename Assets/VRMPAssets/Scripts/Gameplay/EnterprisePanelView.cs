using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// View-side binder for the enterprise panel (world-space uGUI).
    /// Reads <see cref="PlayerState"/> (plus market/bank prices for trade labels)
    /// and dispatches player intents through <see cref="GameActionManager"/>.
    /// All network mutation goes through the host-validated action pipeline —
    /// this class never writes networked state directly, except the owner's
    /// personal auto-produce toggle.
    /// Child elements are located by name so the prefab stays designer-friendly.
    /// </summary>
    public class EnterprisePanelView : MonoBehaviour
    {
        [Header("Optional overrides (auto-found by name when empty)")]
        [SerializeField] TMP_Text m_TitleLabel;
        [SerializeField] TMP_Text m_DescriptionLabel;
        [SerializeField] TMP_Text m_LevelLabel;
        [SerializeField] TMP_Text m_CostLabel;
        [SerializeField] TMP_Text m_OutputLabel;
        [SerializeField] TMP_Text m_MoneyCostLabel;
        [SerializeField] TMP_Text m_ResourcesLabel;
        [SerializeField] Button m_ProduceButton;
        [SerializeField] Button m_UpgradeButton;
        [SerializeField] Toggle m_AutoProduceToggle;

        EnterpriseDisplay m_Display;
        PlayerState m_State;
        CanvasGroup m_CanvasGroup;

        // Dirty-check cache — refreshed only when replicated state changes.
        int m_LastMoney = int.MinValue, m_LastLevel = int.MinValue, m_LastCost = int.MinValue;
        int m_LastOutput = int.MinValue, m_LastEnterprise = int.MinValue;
        bool m_LastAutoProduce;
        bool m_LastProducedThisTurn;
        readonly List<int> m_LastResources = new List<int>(PlayerState.ResourceCount);

        bool m_WarnedMissing;

        /// <summary>Bind to the owning display; call once after spawn.</summary>
        public void Bind(EnterpriseDisplay display)
        {
            m_Display = display;
            EnsureReferences();
            HookControls();
        }

        void EnsureReferences()
        {
            m_TitleLabel ??= FindTMP("TitleLabel");
            m_DescriptionLabel ??= FindTMP("DescriptionLabel");
            m_LevelLabel ??= FindTMP("Level");
            m_CostLabel ??= FindTMP("CostLabel");
            m_OutputLabel ??= FindTMP("OutputLabel");
            m_MoneyCostLabel ??= FindTMP("MoneyCost");
            m_ResourcesLabel ??= FindTMP("Resources");

            m_ProduceButton ??= FindButton("ProduceButton");
            m_UpgradeButton ??= FindButton("UpgradeButton");

            m_AutoProduceToggle = FindToggle("Toggle") ?? m_AutoProduceToggle;

            if (m_CanvasGroup == null)
                m_CanvasGroup = GetComponentInParent<CanvasGroup>();
            if (m_CanvasGroup == null)
            {
                var panelRoot = GetComponentInParent<Canvas>();
                if (panelRoot != null)
                    m_CanvasGroup = panelRoot.GetComponent<CanvasGroup>() ?? panelRoot.gameObject.AddComponent<CanvasGroup>();
            }
        }

        void HookControls()
        {
            if (m_AutoProduceToggle != null)
            {
                m_AutoProduceToggle.onValueChanged.RemoveListener(OnAutoProduceChanged);
                m_AutoProduceToggle.onValueChanged.AddListener(OnAutoProduceChanged);
            }
            if (m_ProduceButton != null)
            {
                m_ProduceButton.onClick.RemoveListener(OnProduceClicked);
                m_ProduceButton.onClick.AddListener(OnProduceClicked);
            }
            if (m_UpgradeButton != null)
            {
                m_UpgradeButton.onClick.RemoveListener(OnUpgradeClicked);
                m_UpgradeButton.onClick.AddListener(OnUpgradeClicked);
            }
        }

        void Update()
        {
            if (m_State == null)
            {
                if (m_Display != null && m_Display.State != null)
                    m_State = m_Display.State;
                return;
            }
            if (IsDirty())
                Refresh(m_State);
        }

        bool IsDirty()
        {
            if (m_State.Money != m_LastMoney || m_State.TrackLevel != m_LastLevel ||
                m_State.CostPerResource != m_LastCost || m_State.OutputAmount != m_LastOutput ||
                m_State.EnterpriseIndex != m_LastEnterprise || m_State.AutoProduce != m_LastAutoProduce ||
                m_State.ProducedThisTurn != m_LastProducedThisTurn)
                return true;
            for (int i = 0; i < PlayerState.ResourceCount; i++)
            {
                if (i >= m_LastResources.Count || m_State.GetResourceAmount((PlayerState.ResourceType)i) != m_LastResources[i])
                    return true;
            }
            return false;
        }

        /// <summary>Full refresh of all labels and control states.</summary>
        public void Refresh(PlayerState state)
        {
            if (state == null)
                return;

            var type = state.EnterpriseType;

            if (m_TitleLabel != null)
                m_TitleLabel.text = PlayerState.GetTypeName(type);
            if (m_DescriptionLabel != null)
                m_DescriptionLabel.text = PlayerState.GetEnterpriseDescription(type);
            if (m_LevelLabel != null)
                m_LevelLabel.text = $"Уровень: {state.TrackLevel}/{PlayerState.MaxProductionLevel} " +
                                     $"({PlayerState.GetLevelTier(state.TrackLevel)})";
            if (m_CostLabel != null)
                m_CostLabel.text = $"Затраты: {state.CostPerResource} каждого ресурса";
            if (m_OutputLabel != null)
                m_OutputLabel.text = $"Производство: {state.GetProductionOutput()} " +
                                      $"(выпуск {state.OutputAmount}, +10%/ур.)";
            if (m_MoneyCostLabel != null)
                m_MoneyCostLabel.text = $"Цена улучшения: {state.GetUpgradeCost()}";

            if (m_ResourcesLabel != null)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                {
                    var rt = (PlayerState.ResourceType)i;
                    sb.Append($"{PlayerState.GetTypeName(rt)}: {state.GetResourceAmount(rt)}   ");
                }
                m_ResourcesLabel.text = sb.ToString();
            }

            if (m_AutoProduceToggle != null && m_AutoProduceToggle.isOn != state.AutoProduce)
                m_AutoProduceToggle.SetIsOnWithoutNotify(state.AutoProduce);

            bool canProduce = state.CanProduce() &&
                              !state.ProducedThisTurn &&
                              state.TrackLevel < PlayerState.MaxProductionLevel;
            if (m_ProduceButton != null)
            {
                m_ProduceButton.interactable = canProduce;
                var label = m_ProduceButton.GetComponentInChildren<TMP_Text>();
                if (label != null)
                {
                    label.text = canProduce ? "Произвести" :
                        state.ProducedThisTurn ? "Уже произведено" :
                        state.TrackLevel >= PlayerState.MaxProductionLevel ? "Макс. уровень" :
                        "Не хватает ресурсов";
                }
            }
            if (m_UpgradeButton != null)
            {
                bool canUpgrade = state.TrackLevel < PlayerState.MaxProductionLevel &&
                                  state.Money >= state.GetUpgradeCost();
                m_UpgradeButton.interactable = canUpgrade;
            }

            // Update cache.
            m_LastMoney = state.Money;
            m_LastLevel = state.TrackLevel;
            m_LastCost = state.CostPerResource;
            m_LastOutput = state.OutputAmount;
            m_LastEnterprise = state.EnterpriseIndex;
            m_LastAutoProduce = state.AutoProduce;
            m_LastProducedThisTurn = state.ProducedThisTurn;
            m_LastResources.Clear();
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                m_LastResources.Add(state.GetResourceAmount((PlayerState.ResourceType)i));

            WarnMissing();
        }

        /// <summary>Enable/disable raycast interaction (owner + own turn only).</summary>
        public void SetInteractable(bool interactable)
        {
            if (m_CanvasGroup == null)
            {
                var panelRoot = GetComponentInParent<Canvas>();
                if (panelRoot != null)
                {
                    m_CanvasGroup = panelRoot.GetComponent<CanvasGroup>() ??
                                    panelRoot.gameObject.AddComponent<CanvasGroup>();
                }
            }
            if (m_CanvasGroup != null)
            {
                m_CanvasGroup.interactable = interactable;
                m_CanvasGroup.blocksRaycasts = interactable;
            }
        }

        void OnProduceClicked()
        {
            if (m_State == null || !m_State.CanProduce())
                return;
            GameActionManager.SendAction(GameActionManager.ActionType.Produce);
        }

        void OnUpgradeClicked()
        {
            if (m_State == null)
                return;
            GameActionManager.SendAction(GameActionManager.ActionType.Upgrade);
        }

        void OnAutoProduceChanged(bool enabled)
        {
            // Personal preference — owner writes own NetworkVariable directly.
            m_State?.SetAutoProduce(enabled);
        }

        // ---------------- Child lookup helpers ----------------

        TMP_Text FindTMP(string baseName)
        {
            var t = FindDeep(transform, baseName) ??
                    FindDeep(transform, baseName + " (TMP)");
            return t != null ? t.GetComponent<TMP_Text>() : null;
        }

        Button FindButton(string name)
        {
            var t = FindDeep(transform, name);
            return t != null ? t.GetComponent<Button>() : null;
        }

        Toggle FindToggle(string name)
        {
            var t = FindDeep(transform, name);
            return t != null ? t.GetComponent<Toggle>() : null;
        }

        static Transform FindDeep(Transform root, string name)
        {
            // Names in the prefab may carry stray whitespace — compare trimmed.
            if (string.Equals(root.name.Trim(), name.Trim(), System.StringComparison.Ordinal))
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        void WarnMissing()
        {
            if (m_WarnedMissing)
                return;
            m_WarnedMissing = true;

            var missing = new List<string>();
            if (m_TitleLabel == null) missing.Add("TitleLabel");
            if (m_DescriptionLabel == null) missing.Add("DescriptionLabel");
            if (m_LevelLabel == null) missing.Add("Level");
            if (m_CostLabel == null) missing.Add("CostLabel");
            if (m_OutputLabel == null) missing.Add("OutputLabel");
            if (m_MoneyCostLabel == null) missing.Add("MoneyCost");
            if (m_ProduceButton == null) missing.Add("ProduceButton");
            if (m_UpgradeButton == null) missing.Add("UpgradeButton");
            if (m_AutoProduceToggle == null) missing.Add("Toggle");
            if (m_ResourcesLabel == null) missing.Add("ResourcesLabel(опционально)");

            if (missing.Count > 0)
                Debug.LogWarning($"[EnterprisePanelView] Не найдены элементы панели: {string.Join(", ", missing)}. " +
                                 "Добавь их в префаб EnterpriseDisplay с указанными именами.");
        }
    }
}
