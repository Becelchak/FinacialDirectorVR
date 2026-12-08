using UnityEngine;
using Unity.Netcode;

namespace XRMultiplayer
{
    /// <summary>
    /// Scene-level bank: fixed price (100 у.е. per 100 units = 1 у.е./unit) and
    /// a limited stock of 100 units per resource type. Owned by the host —
    /// stock mutations happen only on the host inside GameActionManager's
    /// validated action flow; player-side money/resource changes are applied
    /// on the owner via PlayerState RPCs.
    /// </summary>
    public class BankManager : NetworkBehaviour
    {
        public static BankManager Instance { get; private set; }

        /// <summary>Bank price: 100 у.е. per 100 units of any resource = 1 у.е. per unit.</summary>
        public const int PricePerUnit = 1;

        /// <summary>Max stock per resource type.</summary>
        public const int StockCapPerResource = 100;

        /// <summary>Stock per resource, indexed by PlayerState.ResourceType.</summary>
        readonly NetworkList<int> m_Stock = new(
            readPerm: NetworkVariableReadPermission.Everyone,
            writePerm: NetworkVariableWritePermission.Owner);

        public int GetStock(PlayerState.ResourceType type) =>
            (int)type < m_Stock.Count ? m_Stock[(int)type] : 0;

        void Awake()
        {
            Instance = this;
            // Populate stock pre-spawn so initial values replicate to all clients.
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                m_Stock.Add(StockCapPerResource);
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
        }

        /// <summary>True if the bank can sell `amount` units of the resource (stock check).</summary>
        public bool CanSellToPlayer(PlayerState.ResourceType type, int amount) =>
            amount > 0 && GetStock(type) >= amount;

        /// <summary>True if the bank can absorb `amount` units sold by a player (cap check).</summary>
        public bool CanBuyFromPlayer(PlayerState.ResourceType type, int amount) =>
            amount > 0 && GetStock(type) + amount <= StockCapPerResource;

        /// <summary>Host-side: player bought from bank → bank stock decreases.</summary>
        public void BankStockDecrease(PlayerState.ResourceType type, int amount)
        {
            int idx = (int)type;
            if (idx >= 0 && idx < m_Stock.Count)
                m_Stock[idx] = m_Stock[idx] - amount;
        }

        /// <summary>Host-side: player sold to bank → bank stock increases.</summary>
        public void BankStockIncrease(PlayerState.ResourceType type, int amount)
        {
            int idx = (int)type;
            if (idx >= 0 && idx < m_Stock.Count)
                m_Stock[idx] = m_Stock[idx] + amount;
        }

        public void LogStock()
        {
            var sb = new System.Text.StringBuilder("[BankManager] Запас банка:");
            for (int i = 0; i < PlayerState.ResourceCount; i++)
                sb.Append($" {PlayerState.GetTypeName((PlayerState.ResourceType)i)}:{GetStock((PlayerState.ResourceType)i)}");
            Debug.Log(sb.ToString());
        }
    }
}
