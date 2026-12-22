using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;
using System.Text;

namespace XRMultiplayer
{
    /// <summary>
    /// Per-player economic state: enterprise card, starting-conditions card
    /// (capital / resource cost / output), resources, production level and the
    /// auto-production toggle. Owner-authoritative — in Distributed Authority
    /// topology only the object's owner may write its NetworkVariables, so each
    /// player mutates their own state. Host-validated actions arrive via
    /// [Rpc(SendTo.Owner)] methods invoked by GameActionManager/BankManager/
    /// MarketManager.
    /// </summary>
    public class PlayerState : NetworkBehaviour
    {
        /// <summary>Resource/enterprise types — one per production branch (7 total).</summary>
        public enum ResourceType
        {
            Health = 0,
            Food = 1,
            Transport = 2,
            Trade = 3,
            Repair = 4,
            Sport = 5,
            IT = 6,
        }

        public const int ResourceCount = 7;
        public const int MaxProductionLevel = 10;

        /// <summary>Production output multiplier growth per level (+10% per level above 1).</summary>
        const float LevelOutputBonus = 0.10f;

        [Header("Стартовые условия (карта)")]
        [SerializeField] int m_StartingMoneyMin = 400;
        [SerializeField] int m_StartingMoneyMax = 800;
        [SerializeField] int m_ResourceCostMin = 50;
        [SerializeField] int m_ResourceCostMax = 150;
        [SerializeField] int m_OutputMin = 750;
        [SerializeField] int m_OutputMax = 1000;
        [SerializeField] int m_StartingResourceAmount = 50;

        [Header("Улучшение предприятия")]
        [Tooltip("Базовая стоимость +1 уровня за деньги (итог = база * текущий уровень).")]
        [SerializeField] int m_UpgradeCostPerLevel = 300;

        readonly NetworkVariable<int> m_Enterprise = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        readonly NetworkVariable<int> m_Money = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        /// <summary>Production level of the enterprise — position on the player's track (1..MaxProductionLevel).</summary>
        readonly NetworkVariable<int> m_TrackLevel = new(1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        /// <summary>Cost of EACH resource type for one production cycle (100 or 150).</summary>
        readonly NetworkVariable<int> m_CostPerResource = new(100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        /// <summary>Base output of the enterprise's own resource per production cycle (750 or 1000).</summary>
        readonly NetworkVariable<int> m_OutputAmount = new(750,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        /// <summary>When true, production runs automatically at end of turn / start of next turn.</summary>
        readonly NetworkVariable<bool> m_AutoProduce = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        /// <summary>Resource amounts indexed by <see cref="ResourceType"/>.</summary>
        readonly NetworkList<int> m_Resources = new();

        public int EnterpriseIndex => m_Enterprise.Value;
        public int Money => m_Money.Value;
        public int TrackLevel => m_TrackLevel.Value;
        public event System.Action<int> OnTrackLevelChanged;
        public int CostPerResource => m_CostPerResource.Value;
        public int OutputAmount => m_OutputAmount.Value;
        public bool AutoProduce => m_AutoProduce.Value;

        public ResourceType EnterpriseType => (ResourceType)m_Enterprise.Value;

        /// <summary>Whether this player already used their single production this turn.</summary>
        public bool ProducedThisTurn => m_ProducedThisTurn.Value;

        public int GetResourceAmount(ResourceType type) =>
            (int)type < m_Resources.Count ? m_Resources[(int)type] : 0;

        /// <summary>Display name of a resource/enterprise type.</summary>
        public static string GetTypeName(ResourceType type) => type switch
        {
            ResourceType.Health => "Здоровье",
            ResourceType.Food => "Питание",
            ResourceType.Transport => "Транспорт",
            ResourceType.Trade => "Торговля",
            ResourceType.Repair => "Ремонт",
            ResourceType.Sport => "Спорт",
            ResourceType.IT => "IT",
            _ => type.ToString(),
        };

        /// <summary>Short description of an enterprise branch.</summary>
        public static string GetEnterpriseDescription(ResourceType type)
        {
            return type switch
            {
                ResourceType.Health => "Медицинский центр — услуги здравоохранения",
                ResourceType.Food => "Предприятие питания — производство и доставка еды",
                ResourceType.Transport => "Транспортная компания — пассажирские и грузовые перевозки",
                ResourceType.Trade => "Торговая сеть — розничная и оптовая торговля",
                ResourceType.Repair => "Сервисный центр — ремонт и техническое обслуживание",
                ResourceType.Sport => "Спортивный комплекс — фитнес и спортивные услуги",
                ResourceType.IT => "IT-компания — разработка ПО и цифровых сервисов",
                _ => "Предприятие",
            };
        }

        /// <summary>Human-readable level tier for the track.</summary>
        public static string GetLevelTier(int level) => level switch
        {
            <= 2 => "малое предприятие",
            <= 5 => "среднее предприятие",
            <= 8 => "крупное предприятие",
            _ => "монополист уровня",
        };

        /// <summary>One production per turn — replicated so remote panels can show the used state.</summary>
        readonly NetworkVariable<bool> m_ProducedThisTurn = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        TurnManager m_TurnManager;
        int m_LastProcessedTurnIndex = -1;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            m_Enterprise.OnValueChanged += OnStateChanged;
            m_Money.OnValueChanged += OnStateChanged;
            m_TrackLevel.OnValueChanged += OnStateChanged;
            m_TrackLevel.OnValueChanged += OnTrackLevelValueChanged;
            m_Resources.OnListChanged += OnResourcesChanged;

            // Distributed Authority topology forces NetworkVariable write permission
            // to Owner — each player initializes their own state on spawn.
            if (IsOwner)
            {
                InitializeState();
                LogState("СТАРТ ПАРТИИ");
            }
        }

        void Update()
        {
            // TurnManager is a scene singleton that may spawn after players —
            // subscribe lazily once it exists.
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

            // Only react when the turn passes TO this player.
            if (m_TurnManager.CurrentTurnClientId != OwnerClientId)
                return;

            OnMyTurnStarted();
        }

        /// <summary>
        /// Start of the owner's turn: reset the once-per-turn production flag and
        /// run the deferred auto-production attempt (covers the case where
        /// resources were insufficient at the previous end-of-turn check).
        /// </summary>
        void OnMyTurnStarted()
        {
            m_ProducedThisTurn.Value = false;
            if (m_AutoProduce.Value)
                TryProduce("автопроизводство в начале хода");
        }

        /// <summary>
        /// Called by the HUD right before requesting EndTurn: if auto-production
        /// is enabled and production hasn't been used this turn, produce now.
        /// </summary>
        public void OnEndTurnRequested()
        {
            if (!IsOwner || !IsSpawned)
                return;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
                return;
            if (m_AutoProduce.Value && !m_ProducedThisTurn.Value)
                TryProduce("автопроизводство при завершении хода");
        }

        public void SetAutoProduce(bool enabled)
        {
            if (IsOwner && IsSpawned)
                m_AutoProduce.Value = enabled;
        }

        // ---------------- Production ----------------

        /// <summary>True if the player holds at least CostPerResource of EVERY resource type.</summary>
        public bool CanProduce()
        {
            if (m_Resources.Count < ResourceCount)
                return false;
            int cost = m_CostPerResource.Value;
            for (int i = 0; i < ResourceCount; i++)
            {
                if (m_Resources[i] < cost)
                    return false;
            }
            return true;
        }

        /// <summary>Missing-resource summary for UI/console, empty string when CanProduce.</summary>
        public string GetMissingResources()
        {
            if (CanProduce())
                return string.Empty;
            var sb = new StringBuilder();
            int cost = m_CostPerResource.Value;
            for (int i = 0; i < ResourceCount; i++)
            {
                int missing = cost - GetResourceAmount((ResourceType)i);
                if (missing > 0)
                    sb.Append($" {GetTypeName((ResourceType)i)}(-{missing})");
            }
            return sb.ToString();
        }

        /// <summary>Output of one production cycle at the current level (+10% per level above 1).</summary>
        public int GetProductionOutput() =>
            Mathf.RoundToInt(m_OutputAmount.Value * (1f + LevelOutputBonus * (m_TrackLevel.Value - 1)));

        /// <summary>Upgrade cost for the next production level.</summary>
        public int GetUpgradeCost() => m_UpgradeCostPerLevel * m_TrackLevel.Value;

        /// <summary>
        /// Runs one production cycle: consumes CostPerResource of EVERY resource,
        /// produces the enterprise's own resource with the level bonus, then
        /// raises the production level by 1. Once per turn.
        /// </summary>
        public bool TryProduce(string reason = "ручное")
        {
            if (!IsOwner || !IsSpawned)
                return false;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
                return false;
            if (m_TrackLevel.Value >= MaxProductionLevel)
            {
                Debug.Log($"[PlayerState] {name}: уже максимальный {MaxProductionLevel} уровень.");
                return false;
            }
            if (m_ProducedThisTurn.Value)
            {
                Debug.Log($"[PlayerState] {name}: производство уже использовано в этом ходу.");
                return false;
            }
            if (!CanProduce())
            {
                Debug.Log($"[PlayerState] {name}: не хватает ресурсов для производства:{GetMissingResources()}");
                return false;
            }

            int cost = m_CostPerResource.Value;
            for (int i = 0; i < ResourceCount; i++)
                m_Resources[i] = m_Resources[i] - cost;

            int output = GetProductionOutput();
            int own = m_Enterprise.Value;
            m_Resources[own] = m_Resources[own] + output;

            m_TrackLevel.Value = Mathf.Min(m_TrackLevel.Value + 1, MaxProductionLevel);
            m_ProducedThisTurn.Value = true;

            Debug.Log($"[PlayerState] {name}: ПРОИЗВОДСТВО ({reason}) — " +
                      $"-{cost} каждого ресурса → +{output} {GetTypeName(EnterpriseType)}, " +
                      $"уровень {m_TrackLevel.Value}/{MaxProductionLevel}");
            LogState("ПОСЛЕ ПРОИЗВОДСТВА");
            CheckVictory();
            return true;
        }

        /// <summary>
        /// Spends capital to raise the production level by 1 — a voluntary,
        /// money-driven upgrade (per game-designer clarification).
        /// </summary>
        public bool TryUpgrade()
        {
            if (!IsOwner || !IsSpawned)
                return false;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
                return false;
            if (m_TrackLevel.Value >= MaxProductionLevel)
            {
                Debug.Log($"[PlayerState] {name}: уже максимальный {MaxProductionLevel} уровень.");
                return false;
            }
            int cost = GetUpgradeCost();
            if (m_Money.Value < cost)
            {
                Debug.Log($"[PlayerState] {name}: не хватает денег на улучшение " +
                          $"({m_Money.Value}/{cost} у.е.)");
                return false;
            }

            m_Money.Value -= cost;
            m_TrackLevel.Value += 1;
            Debug.Log($"[PlayerState] {name}: УЛУЧШЕНИЕ предприятия за {cost} у.е. → " +
                      $"уровень {m_TrackLevel.Value}/{MaxProductionLevel}");
            LogState("ПОСЛЕ УЛУЧШЕНИЯ");
            CheckVictory();
            return true;
        }

        void CheckVictory()
        {
            if (m_TrackLevel.Value >= MaxProductionLevel)
                Debug.Log($"[PlayerState] {name}: ДОСТИГНУТ {MaxProductionLevel} УРОВЕНЬ — ПОБЕДА!");
        }

        // ---------------- Host-validated actions (invoked via RPC on owner) ----------------

        /// <summary>Purchase `amount` units of `resourceType` at `unitPrice` each. Owner-side apply.</summary>
        [Rpc(SendTo.Owner)]
        public void ApplyBuyRpc(int resourceType, int amount, int unitPrice)
        {
            if (!IsOwner || !IsSpawned)
                return;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
                return;
            if (resourceType < 0 || resourceType >= ResourceCount || amount <= 0 || unitPrice < 0)
                return;

            int cost = amount * unitPrice;
            if (m_Money.Value < cost)
            {
                Debug.LogWarning($"[PlayerState] {name}: покупка отклонена — не хватает денег ({m_Money.Value}/{cost}).");
                return;
            }

            m_Money.Value -= cost;
            m_Resources[resourceType] = m_Resources[resourceType] + amount;
            Debug.Log($"[PlayerState] {name}: покупка {amount}×{GetTypeName((ResourceType)resourceType)} " +
                      $"по {unitPrice} у.е. = {cost} у.е.");
            LogState("ПОКУПКА");
        }

        /// <summary>Sell `amount` units of `resourceType` at `unitPrice` each. Owner-side apply.</summary>
        [Rpc(SendTo.Owner)]
        public void ApplySellRpc(int resourceType, int amount, int unitPrice)
        {
            if (!IsOwner || !IsSpawned)
                return;
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
                return;
            if (resourceType < 0 || resourceType >= ResourceCount || amount <= 0 || unitPrice < 0)
                return;
            if (GetResourceAmount((ResourceType)resourceType) < amount)
            {
                Debug.LogWarning($"[PlayerState] {name}: продажа отклонена — мало ресурса.");
                return;
            }

            m_Resources[resourceType] = m_Resources[resourceType] - amount;
            m_Money.Value += amount * unitPrice;
            Debug.Log($"[PlayerState] {name}: продажа {amount}×{GetTypeName((ResourceType)resourceType)} " +
                      $"по {unitPrice} у.е. = +{amount * unitPrice} у.е.");
            LogState("ПРОДАЖА");
        }

        /// <summary>Host-validated production request → runs on the owner.</summary>
        [Rpc(SendTo.Owner)]
        public void ProduceRpc() => TryProduce("по запросу хоста");

        /// <summary>Host-validated upgrade request → runs on the owner.</summary>
        [Rpc(SendTo.Owner)]
        public void UpgradeRpc() => TryUpgrade();

        void OnStateChanged(int oldValue, int newValue)
        {
            if (IsOwner)
                LogState("ОБНОВЛЕНИЕ");
        }

        void OnTrackLevelValueChanged(int oldValue, int newValue)
        {
            OnTrackLevelChanged?.Invoke(newValue);
        }

        // Resource-list changes are too chatty to log individually —
        // meaningful actions already call LogState explicitly.
        void OnResourcesChanged(NetworkListEvent<int> e) { }

        void InitializeState()
        {
            var rng = new System.Random();
            m_Enterprise.Value = rng.Next(ResourceCount);
            m_Money.Value = rng.Next(m_StartingMoneyMin, m_StartingMoneyMax + 1);
            m_CostPerResource.Value = rng.Next(m_ResourceCostMin, m_ResourceCostMax + 1);
            m_OutputAmount.Value = rng.Next(m_OutputMin, m_OutputMax + 1);
            m_TrackLevel.Value = 1;
            m_AutoProduce.Value = false;
            m_ProducedThisTurn.Value = false;

            m_Resources.Clear();
            for (int i = 0; i < ResourceCount; i++)
                m_Resources.Add(m_StartingResourceAmount);
        }

        void LogState(string reason)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[PlayerState] === СОСТОЯНИЕ ИГРОКА ({reason}) ===");
            sb.AppendLine($"  Клиент: {OwnerClientId}");

            var type = EnterpriseType;
            sb.AppendLine($"  Предприятие: {GetTypeName(type)} — {GetEnterpriseDescription(type)}");
            sb.AppendLine($"  Карта условий: капитал {Money}, затраты {CostPerResource}/ресурс, " +
                          $"выпуск {OutputAmount} (ур.1)");
            sb.AppendLine($"  Капитал: {Money}");
            sb.AppendLine($"  Уровень производства: {TrackLevel}/{MaxProductionLevel} " +
                          $"({GetLevelTier(TrackLevel)})");
            sb.AppendLine($"  Автопроизводство: {(AutoProduce ? "ВКЛ" : "выкл")}, " +
                          $"произведено в этом ходу: {(m_ProducedThisTurn.Value ? "да" : "нет")}");

            sb.Append("  Ресурсы:");
            for (int i = 0; i < ResourceCount; i++)
                sb.Append($" {GetTypeName((ResourceType)i)}:{GetResourceAmount((ResourceType)i)}");
            sb.AppendLine();
            sb.AppendLine("===================================");

            Debug.Log(sb.ToString());
        }
    }
}
