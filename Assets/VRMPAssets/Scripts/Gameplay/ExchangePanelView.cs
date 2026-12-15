using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

namespace XRMultiplayer
{
    /// <summary>
    /// Exchange (trade) panel view — the per-player trading window.
    /// Two layout modes are supported:
    ///  - STATIC: one row container per resource, named after the resource
    ///    ("Coal", "Oil", "Iron Ore", ...) or wired manually via m_Rows with
    ///    ResourceIndex set — all rows always visible, paging disabled.
    ///  - PAGED: generic slots "ExchangeRow_0".."ExchangeRow_N" (ResourceIndex
    ///    = -1) showing PageCount = ceil(7 / slots) pages flipped by
    ///    Prev/Next buttons.
    ///
    /// Each row shows the market price, a quantity stepper (- / amount / +)
    /// and Buy/Sell buttons dispatching BuyFromMarket / SellToMarket intents —
    /// the host validates turn ownership. Amounts are remembered per resource
    /// across pages.
    ///
    /// Inner element lookup is name-tolerant: price = name contains "Price",
    /// amount = contains "Amount", name label = TMP containing "Label" but not
    /// "Price"/"Amount"; buttons matched exactly (MinusButton, PlusButton,
    /// BuyButton, SellButton). Paging controls: "PrevPageButton"/"PrevButton",
    /// "NextPageButton"/"NextButton", "PageLabel"/"Page Label".
    /// </summary>
    public class ExchangePanelView : MonoBehaviour
    {
        [System.Serializable]
        public class ExchangeRow
        {
            [Tooltip("Row container — hidden entirely when the slot has no resource to show.")]
            public GameObject Root;
            [Tooltip("Fixed resource index (PlayerState.ResourceType). -1 = paged slot.")]
            public int ResourceIndex = -1;
            public TMP_Text NameLabel;
            public TMP_Text PriceLabel;
            public TMP_Text AmountLabel;
            public Button MinusButton;
            public Button PlusButton;
            public Button BuyButton;
            public Button SellButton;
        }

        [Header("Rows (serialized bindings; auto-found when empty)")]
        [SerializeField] List<ExchangeRow> m_Rows = new List<ExchangeRow>();

        [Header("Paging")]
        [Tooltip("Static mode: resources shown per page (e.g. 4 of 7). 0 = all on one page. " +
                 "Paged-slot mode: ignored — page size = number of row slots.")]
        [SerializeField] int m_RowsPerPage = 4;
        [SerializeField] Button m_PrevPageButton;
        [SerializeField] Button m_NextPageButton;
        [SerializeField] TMP_Text m_PageLabel;

        [Header("Quantity stepper")]
        [SerializeField] int m_DefaultAmount = 10;
        [SerializeField] int m_StepSize = 10;
        [SerializeField] int m_MinAmount = 1;
        [SerializeField] int m_MaxAmount = 999;

        EnterpriseDisplay m_Display;
        PlayerState m_State;
        CanvasGroup m_CanvasGroup;

        readonly int[] m_Amounts = new int[PlayerState.ResourceCount];
        readonly int[] m_LastPrices = new int[PlayerState.ResourceCount];
        int m_LastMoney = int.MinValue;
        int m_Page;
        readonly List<int> m_LastResources = new List<int>(PlayerState.ResourceCount);
        bool m_Interactable = true;
        bool m_WarnedMissing;

        /// <summary>True when every row is bound to a fixed resource.</summary>
        bool StaticMode => m_Rows.Count > 0 && m_Rows.TrueForAll(r => r != null && r.ResourceIndex >= 0);

        /// <summary>Resources per page in static mode (all rows = one page).</summary>
        int StaticPageSize => m_RowsPerPage > 0 ? m_RowsPerPage : PlayerState.ResourceCount;

        int PageCount
        {
            get
            {
                if (m_Rows.Count == 0)
                    return 1;
                if (StaticMode)
                    return Mathf.Max(1, Mathf.CeilToInt(PlayerState.ResourceCount / (float)StaticPageSize));
                return Mathf.Max(1, Mathf.CeilToInt(PlayerState.ResourceCount / (float)m_Rows.Count));
            }
        }

        /// <summary>Resource index a row slot displays on the current page.</summary>
        int ResourceIndexFor(int slot)
        {
            var row = m_Rows[slot];
            if (row != null && row.ResourceIndex >= 0)
                return row.ResourceIndex;
            return m_Page * m_Rows.Count + slot;
        }

        /// <summary>Bind to the owning display; call once after spawn.</summary>
        public void Bind(EnterpriseDisplay display)
        {
            m_Display = display;
            EnsureReferences();
            HookControls();
        }

        void EnsureReferences()
        {
            m_PrevPageButton ??= FindButton("PrevPageButton") ?? FindButton("PrevButton");
            m_NextPageButton ??= FindButton("NextPageButton") ?? FindButton("NextButton");
            m_PageLabel ??= FindTMP("PageLabel") ?? FindTMP("Page Label");

            if (m_Rows.Count == 0)
                AutoFindRows();

            for (int i = 0; i < PlayerState.ResourceCount; i++)
                m_Amounts[i] = m_DefaultAmount;

            if (m_CanvasGroup == null)
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas != null)
                    m_CanvasGroup = canvas.GetComponent<CanvasGroup>() ??
                                    canvas.gameObject.AddComponent<CanvasGroup>();
            }
        }

        /// <summary>
        /// Finds row containers: "ExchangeRow_N" paged slots and/or containers
        /// named after a resource (static rows). Search scope: the panel this
        /// view sits on (parent canvas), falling back to own children.
        /// </summary>
        void AutoFindRows()
        {
            var scope = GetComponentInParent<Canvas>()?.transform ?? transform;

            var candidates = new List<(int order, int resIdx, Transform t)>();
            CollectRowContainers(scope, candidates);
            candidates.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.resIdx.CompareTo(b.resIdx));

            foreach (var (_, resIdx, t) in candidates)
            {
                m_Rows.Add(new ExchangeRow
                {
                    Root = t.gameObject,
                    ResourceIndex = resIdx,
                    NameLabel = FindRowLabel(t, RowLabelKind.Name),
                    PriceLabel = FindRowLabel(t, RowLabelKind.Price),
                    AmountLabel = FindRowLabel(t, RowLabelKind.Amount),
                    MinusButton = FindButtonIn(t, "MinusButton"),
                    PlusButton = FindButtonIn(t, "PlusButton"),
                    BuyButton = FindButtonIn(t, "BuyButton"),
                    SellButton = FindButtonIn(t, "SellButton"),
                });
            }
        }

        enum RowLabelKind { Name, Price, Amount }

        static void CollectRowContainers(Transform root, List<(int, int, Transform)> results)
        {
            const string slotPrefix = "ExchangeRow_";
            foreach (Transform child in root)
            {
                var n = child.name.Trim();
                var norm = Normalize(n);

                if (n.StartsWith(slotPrefix) &&
                    int.TryParse(n.Substring(slotPrefix.Length), out int order))
                {
                    results.Add((order, -1, child));
                }
                else if (ResourceIndexByName.TryGetValue(norm, out int resIdx))
                {
                    results.Add((resIdx, resIdx, child));
                }
                else
                {
                    CollectRowContainers(child, results);
                }
            }
        }

        /// <summary>Normalized container name → resource index (enum-name based).</summary>
        static readonly Dictionary<string, int> ResourceIndexByName = BuildResourceMap();

        static Dictionary<string, int> BuildResourceMap()
        {
            var map = new Dictionary<string, int>();
            for (int i = 0; i < PlayerState.ResourceCount; i++)
            {
                var type = (PlayerState.ResourceType)i;
                map[Normalize(type.ToString())] = i;
            }
            return map;
        }

        static string Normalize(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s.Trim().ToLowerInvariant())
                if (char.IsLetterOrDigit(c))
                    sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Tolerant label lookup inside a row container.</summary>
        static TMP_Text FindRowLabel(Transform row, RowLabelKind kind)
        {
            TMP_Text fallback = null;
            foreach (var tmp in row.GetComponentsInChildren<TMP_Text>(true))
            {
                var n = tmp.name.ToLowerInvariant();
                switch (kind)
                {
                    case RowLabelKind.Price:
                        if (n.Contains("price")) return tmp;
                        break;
                    case RowLabelKind.Amount:
                        if (n.Contains("amount")) return tmp;
                        break;
                    case RowLabelKind.Name:
                        if (n.Contains("label") && !n.Contains("price") && !n.Contains("amount"))
                        {
                            if (fallback == null) fallback = tmp;
                        }
                        break;
                }
            }
            return fallback;
        }

        void HookControls()
        {
            // Slot index captured; resource resolved at click time so paging
            // can never send a stale resource type.
            for (int slot = 0; slot < m_Rows.Count; slot++)
            {
                var row = m_Rows[slot];
                if (row == null) continue;
                int s = slot; // capture per-iteration — lambdas must not share the loop variable

                if (row.MinusButton != null)
                {
                    row.MinusButton.onClick.RemoveAllListeners();
                    row.MinusButton.onClick.AddListener(() => ChangeAmount(ResourceIndexFor(s), -m_StepSize));
                }
                if (row.PlusButton != null)
                {
                    row.PlusButton.onClick.RemoveAllListeners();
                    row.PlusButton.onClick.AddListener(() => ChangeAmount(ResourceIndexFor(s), +m_StepSize));
                }
                if (row.BuyButton != null)
                {
                    row.BuyButton.onClick.RemoveAllListeners();
                    row.BuyButton.onClick.AddListener(() => OnTrade(ResourceIndexFor(s), buy: true));
                }
                if (row.SellButton != null)
                {
                    row.SellButton.onClick.RemoveAllListeners();
                    row.SellButton.onClick.AddListener(() => OnTrade(ResourceIndexFor(s), buy: false));
                }
            }

            if (m_PrevPageButton != null)
            {
                m_PrevPageButton.onClick.RemoveListener(OnPrevPage);
                m_PrevPageButton.onClick.AddListener(OnPrevPage);
            }
            if (m_NextPageButton != null)
            {
                m_NextPageButton.onClick.RemoveListener(OnNextPage);
                m_NextPageButton.onClick.AddListener(OnNextPage);
            }
        }

        void OnPrevPage()
        {
            m_Page = (m_Page - 1 + PageCount) % PageCount;
            Refresh();
        }

        void OnNextPage()
        {
            m_Page = (m_Page + 1) % PageCount;
            Refresh();
        }

        void ChangeAmount(int resIdx, int delta)
        {
            if (resIdx < 0 || resIdx >= PlayerState.ResourceCount)
                return;
            m_Amounts[resIdx] = Mathf.Clamp(m_Amounts[resIdx] + delta, m_MinAmount, m_MaxAmount);
            Refresh();
        }

        void OnTrade(int resIdx, bool buy)
        {
            if (m_State == null || resIdx < 0 || resIdx >= PlayerState.ResourceCount)
                return;
            GameActionManager.SendAction(buy
                ? GameActionManager.ActionType.BuyFromMarket
                : GameActionManager.ActionType.SellToMarket, resIdx, m_Amounts[resIdx]);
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
                if (MarketManager.Instance != null &&
                    MarketManager.Instance.GetPrice((PlayerState.ResourceType)i) != m_LastPrices[i])
                    return true;
            }
            return false;
        }

        /// <summary>Full refresh of all visible row slots and page controls.</summary>
        public void Refresh()
        {
            var market = MarketManager.Instance;
            var state = m_State;
            int pages = PageCount;
            if (m_Page >= pages) m_Page = pages - 1;

            for (int slot = 0; slot < m_Rows.Count; slot++)
            {
                var row = m_Rows[slot];
                if (row == null) continue;
                int idx = ResourceIndexFor(slot);
                bool valid = idx >= 0 && idx < PlayerState.ResourceCount;
                // Static named rows: only those belonging to the current page
                // window are shown — the rest are hidden entirely.
                if (valid && StaticMode)
                    valid = idx / StaticPageSize == m_Page;

                if (!valid)
                {
                    SetRowEmpty(row);
                    continue;
                }

                var type = (PlayerState.ResourceType)idx;
                int price = market != null ? market.GetPrice(type) : BankManager.PricePerUnit;
                int amount = m_Amounts[idx];
                m_LastPrices[idx] = price;

                SetRowActive(row, true);
                if (row.NameLabel != null)
                    row.NameLabel.text = PlayerState.GetTypeName(type);
                if (row.PriceLabel != null)
                    row.PriceLabel.text = $"{price} у.е.";
                if (row.AmountLabel != null)
                    row.AmountLabel.text = amount.ToString();

                bool canBuy = state != null && state.Money >= price * amount;
                bool canSell = state != null && state.GetResourceAmount(type) >= amount;
                if (row.BuyButton != null) row.BuyButton.interactable = canBuy && m_Interactable;
                if (row.SellButton != null) row.SellButton.interactable = canSell && m_Interactable;
                if (row.MinusButton != null) row.MinusButton.interactable = m_Interactable;
                if (row.PlusButton != null) row.PlusButton.interactable = m_Interactable;
            }

            if (m_PageLabel != null)
                m_PageLabel.text = $"{m_Page + 1}/{pages}";
            bool showPaging = pages > 1;
            if (m_PrevPageButton != null) m_PrevPageButton.gameObject.SetActive(showPaging);
            if (m_NextPageButton != null) m_NextPageButton.gameObject.SetActive(showPaging);

            if (state != null)
            {
                m_LastMoney = state.Money;
                m_LastResources.Clear();
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                    m_LastResources.Add(state.GetResourceAmount((PlayerState.ResourceType)i));
            }

            WarnMissing();
        }

        static void SetRowEmpty(ExchangeRow row)
        {
            if (row.Root != null)
            {
                row.Root.SetActive(false);
                return;
            }
            if (row.NameLabel != null) row.NameLabel.text = "";
            if (row.PriceLabel != null) row.PriceLabel.text = "";
            if (row.AmountLabel != null) row.AmountLabel.text = "";
            if (row.BuyButton != null) row.BuyButton.interactable = false;
            if (row.SellButton != null) row.SellButton.interactable = false;
            if (row.MinusButton != null) row.MinusButton.interactable = false;
            if (row.PlusButton != null) row.PlusButton.interactable = false;
        }

        static void SetRowActive(ExchangeRow row, bool active)
        {
            if (row.Root != null && !row.Root.activeSelf)
                row.Root.SetActive(true);
        }

        /// <summary>Enable/disable raycast interaction (owner + own turn only).</summary>
        public void SetInteractable(bool interactable)
        {
            m_Interactable = interactable;
            if (m_CanvasGroup != null)
            {
                m_CanvasGroup.interactable = interactable;
                m_CanvasGroup.blocksRaycasts = interactable;
            }
            Refresh();
        }

        // ---------------- Child lookup helpers ----------------

        TMP_Text FindTMP(string baseName)
        {
            var t = FindDeep(transform, baseName) ?? FindDeep(transform, baseName + " (TMP)");
            return t != null ? t.GetComponent<TMP_Text>() : null;
        }

        Button FindButton(string name)
        {
            var t = FindDeep(transform, name);
            return t != null ? t.GetComponent<Button>() : null;
        }

        static Button FindButtonIn(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<Button>() : null;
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
            if (m_Rows.Count == 0)
                Debug.LogWarning("[ExchangePanelView] Не найдены строки обмена. " +
                                 "Нужны контейнеры ресурсов (Coal/Oil/... или ExchangeRow_N) " +
                                 "или заполненные биндинги в инспекторе.");
        }
    }
}
