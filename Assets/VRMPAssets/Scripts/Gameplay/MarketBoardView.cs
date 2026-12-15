using UnityEngine;
using TMPro;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// Read-only price board for the shared exchange panel (e.g. BurseTableHud
    /// in the middle of the table). Polls <see cref="MarketManager"/> prices —
    /// they are NetworkVariables readable by every client — and refreshes the
    /// per-resource labels only when a price actually changes.
    ///
    /// Child elements are located by serialized bindings or by name convention:
    /// "PriceLabel_0".."PriceLabel_6" (index = PlayerState.ResourceType),
    /// optionally with " (TMP)" suffix.
    /// </summary>
    public class MarketBoardView : MonoBehaviour
    {
        [System.Serializable]
        public class PriceBinding
        {
            public PlayerState.ResourceType ResourceType;
            public TMP_Text Label;
        }

        [Header("Price labels (serialized bindings; auto-found when empty)")]
        [SerializeField] List<PriceBinding> m_PriceLabels = new List<PriceBinding>();

        MarketManager m_Market;
        bool m_WarnedMissing;

        readonly int[] m_LastPrices = new int[PlayerState.ResourceCount];
        bool m_HasCache;

        void Update()
        {
            if (m_Market == null)
            {
                m_Market = MarketManager.Instance;
                if (m_Market == null)
                    return;
                EnsureReferences();
            }

            if (IsDirty())
                Refresh();
        }

        bool IsDirty()
        {
            if (!m_HasCache)
                return true;
            for (int i = 0; i < PlayerState.ResourceCount; i++)
            {
                if (m_Market.GetPrice((PlayerState.ResourceType)i) != m_LastPrices[i])
                    return true;
            }
            return false;
        }

        void Refresh()
        {
            for (int i = 0; i < PlayerState.ResourceCount; i++)
            {
                var type = (PlayerState.ResourceType)i;
                int price = m_Market.GetPrice(type);
                m_LastPrices[i] = price;

                foreach (var b in m_PriceLabels)
                {
                    if (b?.Label != null && b.ResourceType == type)
                        b.Label.text = $"{PlayerState.GetTypeName(type)}: {price} у.е.";
                }
            }
            m_HasCache = true;
            WarnMissing();
        }

        void EnsureReferences()
        {
            if (m_PriceLabels.Count == 0)
            {
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                {
                    var label = FindTMP($"PriceLabel_{i}");
                    if (label != null)
                        m_PriceLabels.Add(new PriceBinding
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
            if (m_PriceLabels.Count == 0)
                Debug.LogWarning("[MarketBoardView] Не найдены элементы цен. " +
                                 "Добавь PriceLabel_0..6 (TMP) или заполни биндинги в инспекторе.");
        }
    }
}
