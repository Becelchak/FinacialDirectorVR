using UnityEngine;
using Unity.Netcode;

namespace XRMultiplayer
{
    /// <summary>
    /// Host-side dispatcher for player game actions. Scene NetworkObject owned
    /// by the host — clients send requests via <see cref="SendAction"/>, which
    /// routes them through <see cref="RequestActionRpc"/> to the owner (host).
    /// The host validates turn/state (NetworkVariables are world-readable),
    /// updates shared objects (bank stock, market prices) itself, and applies
    /// player-state mutations on the owner via PlayerState RPCs.
    /// </summary>
    public class GameActionManager : NetworkBehaviour
    {
        public static GameActionManager Instance { get; private set; }

        /// <summary>Game action identifiers sent by clients.</summary>
        public enum ActionType
        {
            None = 0,
            BuyFromBank = 1,     // paramA = ResourceType, paramB = amount
            SellToBank = 2,      // paramA = ResourceType, paramB = amount
            BuyFromMarket = 3,   // paramA = ResourceType, paramB = amount
            SellToMarket = 4,    // paramA = ResourceType, paramB = amount
            Produce = 5,         // one production cycle
            Upgrade = 6,         // spend capital for +1 production level
        }

        void Awake()
        {
            Instance = this;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Request the host to perform a game action on behalf of the sender.
        /// Executed on the host (object owner).
        /// </summary>
        [Rpc(SendTo.Owner)]
        public void RequestActionRpc(int actionType, int paramA, int paramB, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;

            // Game over — no further actions.
            if (GameEndManager.Instance != null && GameEndManager.Instance.GameOver)
            {
                Debug.LogWarning($"[GameActionManager] Action {actionType} rejected: game over.");
                return;
            }

            // Only the player whose turn it is may act.
            var tm = TurnManager.Instance;
            if (tm == null || tm.CurrentTurnClientId != senderId)
            {
                Debug.LogWarning($"[GameActionManager] Action {actionType} rejected: not sender's turn " +
                                 $"(turn client {tm?.CurrentTurnClientId}, sender {senderId}).");
                return;
            }

            if (!XRINetworkGameManager.Instance.TryGetPlayerByID(senderId, out XRINetworkPlayer player) ||
                player == null)
            {
                Debug.LogWarning($"[GameActionManager] Action {actionType} rejected: player {senderId} not found.");
                return;
            }

            var ps = player.GetComponent<PlayerState>();
            if (ps == null)
            {
                Debug.LogWarning($"[GameActionManager] Action {actionType} rejected: no PlayerState on {senderId}.");
                return;
            }

            var type = (PlayerState.ResourceType)paramA;
            int amount = paramB;

            switch ((ActionType)actionType)
            {
                case ActionType.BuyFromBank:
                    HandleBankTrade(ps, type, amount, buy: true);
                    break;
                case ActionType.SellToBank:
                    HandleBankTrade(ps, type, amount, buy: false);
                    break;
                case ActionType.BuyFromMarket:
                    HandleMarketTrade(ps, type, amount, buy: true);
                    break;
                case ActionType.SellToMarket:
                    HandleMarketTrade(ps, type, amount, buy: false);
                    break;
                case ActionType.Produce:
                    ps.ProduceRpc();
                    break;
                case ActionType.Upgrade:
                    ps.UpgradeRpc();
                    break;
                default:
                    Debug.LogWarning($"[GameActionManager] Unknown action {actionType} from {senderId}.");
                    break;
            }
        }

        void HandleBankTrade(PlayerState ps, PlayerState.ResourceType type, int amount, bool buy)
        {
            var bank = BankManager.Instance;
            if (bank == null)
            {
                Debug.LogWarning("[GameActionManager] BankManager missing.");
                return;
            }

            if (buy)
            {
                int cost = amount * BankManager.PricePerUnit;
                if (!bank.CanSellToPlayer(type, amount))
                {
                    Debug.LogWarning($"[GameActionManager] Bank buy rejected: stock {bank.GetStock(type)} < {amount}.");
                    return;
                }
                if (ps.Money < cost)
                {
                    Debug.LogWarning($"[GameActionManager] Bank buy rejected: money {ps.Money} < {cost}.");
                    return;
                }
                bank.BankStockDecrease(type, amount);
                ps.ApplyBuyRpc((int)type, amount, BankManager.PricePerUnit);
                bank.LogStock();
            }
            else
            {
                if (ps.GetResourceAmount(type) < amount)
                {
                    Debug.LogWarning($"[GameActionManager] Bank sell rejected: player has {ps.GetResourceAmount(type)} < {amount}.");
                    return;
                }
                if (!bank.CanBuyFromPlayer(type, amount))
                {
                    Debug.LogWarning($"[GameActionManager] Bank sell rejected: stock {bank.GetStock(type)} + {amount} > cap.");
                    return;
                }
                bank.BankStockIncrease(type, amount);
                ps.ApplySellRpc((int)type, amount, BankManager.PricePerUnit);
                bank.LogStock();
            }
        }

        void HandleMarketTrade(PlayerState ps, PlayerState.ResourceType type, int amount, bool buy)
        {
            var market = MarketManager.Instance;
            if (market == null)
            {
                Debug.LogWarning("[GameActionManager] MarketManager missing.");
                return;
            }

            int unitPrice = market.GetPrice(type);
            if (buy)
            {
                int cost = amount * unitPrice;
                if (ps.Money < cost)
                {
                    Debug.LogWarning($"[GameActionManager] Market buy rejected: money {ps.Money} < {cost}.");
                    return;
                }
                ps.ApplyBuyRpc((int)type, amount, unitPrice);
            }
            else
            {
                if (ps.GetResourceAmount(type) < amount)
                {
                    Debug.LogWarning($"[GameActionManager] Market sell rejected: player has {ps.GetResourceAmount(type)} < {amount}.");
                    return;
                }
                ps.ApplySellRpc((int)type, amount, unitPrice);
            }
        }

        /// <summary>Client-side helper: send an action request to the host.</summary>
        public static void SendAction(ActionType type, int paramA = 0, int paramB = 0)
        {
            if (Instance == null || !Instance.IsSpawned)
            {
                Debug.LogWarning("[GameActionManager] Not spawned — action dropped.");
                return;
            }
            Instance.RequestActionRpc((int)type, paramA, paramB);
        }
    }
}
