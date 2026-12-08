using UnityEngine;
using Unity.Netcode;

namespace XRMultiplayer
{
    /// <summary>
    /// Scene-level market: a per-resource price (у.е. per unit) that is re-rolled
    /// by the host at the start of every turn within a configurable range.
    /// Unlimited stock — the market is the floating-price venue, while the bank
    /// remains the fixed-price, limited-stock fallback.
    /// </summary>
    public class MarketManager : NetworkBehaviour
    {
        public static MarketManager Instance { get; private set; }

        [Header("Диапазон цен (у.е. за 1 ед., действует на все ресурсы)")]
        [SerializeField] int m_PriceMin = 1;
        [SerializeField] int m_PriceMax = 3;

        /// <summary>Current price per unit, indexed by PlayerState.ResourceType.</summary>
        readonly NetworkList<int> m_Prices = new(
            readPerm: NetworkVariableReadPermission.Everyone,
            writePerm: NetworkVariableWritePermission.Owner);

        TurnManager m_TurnManager;
        int m_LastProcessedTurnIndex = -1;

        public int GetPrice(PlayerState.ResourceType type) =>
            (int)type < m_Prices.Count ? m_Prices[(int)type] : BankManager.PricePerUnit;

        void Awake()
        {
            Instance = this;
            RollPricesLocal();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            // TurnManager may spawn after this object — subscribe lazily.
            if (m_TurnManager == null)
            {
                m_TurnManager = TurnManager.Instance;
                if (m_TurnManager != null)
                    m_TurnManager.OnTurnChanged += OnTurnChanged;
            }
        }

        void OnTurnChanged()
        {
            if (!IsOwner || m_TurnManager == null)
                return;

            int index = m_TurnManager.CurrentTurnIndex;
            if (index == m_LastProcessedTurnIndex)
                return;
            m_LastProcessedTurnIndex = index;

            RollPricesLocal();
            LogPrices();
        }

        /// <summary>Re-roll all resource prices. Host-only (owner of this scene object).</summary>
        void RollPricesLocal()
        {
            if (m_Prices.Count < PlayerState.ResourceCount)
            {
                m_Prices.Clear();
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                    m_Prices.Add(0);
            }
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                m_Prices[i] = Random.Range(m_PriceMin, m_PriceMax + 1);
        }

        public void LogPrices()
        {
            var sb = new System.Text.StringBuilder("[MarketManager] Цены рынка:");
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                sb.Append($" {PlayerState.GetTypeName((PlayerState.ResourceType)i)}:{GetPrice((PlayerState.ResourceType)i)}");
            Debug.Log(sb.ToString());
        }
    }
}
