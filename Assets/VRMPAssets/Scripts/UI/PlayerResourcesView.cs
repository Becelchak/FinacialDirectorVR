using UnityEngine;
using TMPro;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// Personal resources & capital panel for the LOCAL player.
    /// Shows only capital and the 7 resource amounts — production costs,
    /// output, level and enterprise description live on the enterprise panel
    /// (<see cref="EnterprisePanelView"/>).
    ///
    /// Each resource label is described by a serialized binding (resource
    /// type + TMP reference) so the designer can wire labels in any order.
    /// When the binding list is empty, labels are auto-found by name:
    /// "ResourceLabel_0".."ResourceLabel_6" (index = PlayerState.ResourceType).
    /// </summary>
    public class PlayerResourcesView : MonoBehaviour
    {
        [System.Serializable]
        public class ResourceLabelBinding
        {
            public PlayerState.ResourceType ResourceType;
            public TMP_Text Label;
        }

        [Header("Capital")]
        [SerializeField] TMP_Text m_MoneyLabel;

        [Header("Resources (serialized bindings; auto-found when empty)")]
        [SerializeField] List<ResourceLabelBinding> m_ResourceLabels = new List<ResourceLabelBinding>();

        private PlayerState m_State;
        private bool m_WarnedMissing;
        private CanvasGroup m_CanvasGroup;

        // Dirty-check cache.
        int m_LastMoney = int.MinValue;
        readonly List<int> m_LastResources = new List<int>(PlayerState.ResourceCount);

        private void Awake()
        {
            m_CanvasGroup = GetComponent<CanvasGroup>();
        }

        void Update()
        {
            // Local player may spawn after this view — resolve lazily.
            if (m_State == null)
            {
                var lp = XRINetworkPlayer.LocalPlayer;
                if (lp != null)
                    m_State = lp.GetComponent<PlayerState>();
                if (m_State == null)
                    return;
                EnsureReferences();
            }

            if (IsDirty())
                Refresh();
        }

        bool IsDirty()
        {
            if (m_State.Money != m_LastMoney)
                return true;
            for (int i = 0; i < PlayerState.ResourceCount; i++)
            {
                if (i >= m_LastResources.Count ||
                    m_State.GetResourceAmount((PlayerState.ResourceType)i) != m_LastResources[i])
                    return true;
            }
            return false;
        }

        void Refresh()
        {
            var state = m_State;

            if (m_MoneyLabel != null)
                m_MoneyLabel.text = $"Капитал: {state.Money}.";

            foreach (var binding in m_ResourceLabels)
            {
                if (binding?.Label == null)
                    continue;
                int idx = (int)binding.ResourceType;
                if (idx < 0 || idx >= PlayerState.ResourceCount)
                    continue;
                binding.Label.text =
                    $"{PlayerState.GetTypeName(binding.ResourceType)}: " +
                    $"{state.GetResourceAmount(binding.ResourceType)}";
            }

            m_LastMoney = state.Money;
            m_LastResources.Clear();
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                m_LastResources.Add(state.GetResourceAmount((PlayerState.ResourceType)i));

            WarnMissing();
            CheckVisibility();
        }


        void CheckVisibility()
        {
            if (m_CanvasGroup.alpha != 1f)
            {
                m_CanvasGroup.alpha = 1f;
                m_CanvasGroup.interactable = true;
            }
        }
        void EnsureReferences()
        {
            m_MoneyLabel ??= FindTMP("MoneyLabel");

            // No serialized bindings → auto-find by naming convention.
            if (m_ResourceLabels.Count == 0)
            {
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                {
                    var label = FindTMP($"ResourceLabel_{i}");
                    if (label != null)
                        m_ResourceLabels.Add(new ResourceLabelBinding
                        {
                            ResourceType = (PlayerState.ResourceType)i,
                            Label = label
                        });
                }
            }
        }

        TMP_Text FindTMP(string baseName)
        {
            var t = FindDeep(transform, baseName) ?? FindDeep(transform, baseName + " (TMP)");
            return t != null ? t.GetComponent<TMP_Text>() : null;
        }

        static Transform FindDeep(Transform root, string name)
        {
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
            if (m_MoneyLabel == null) missing.Add("MoneyLabel");
            if (m_ResourceLabels.Count == 0)
                missing.Add("ResourceLabels (биндинги или ResourceLabel_0..6)");

            if (missing.Count > 0)
                Debug.LogWarning($"[PlayerResourcesView] Не найдены элементы: {string.Join(", ", missing)}");
        }
    }
}
