using UnityEngine;

namespace XRMultiplayer
{
    /// <summary>
    /// View-side visual for the enterprise model. Instantiates the assigned
    /// model prefab under its transform, tints placeholder models per
    /// <see cref="PlayerState.ResourceType"/>, and toggles Slot_01..Slot_10
    /// according to the player's current production level.
    /// </summary>
    public class EnterpriseModelView : MonoBehaviour
    {
        [Header("Model")]
        [Tooltip("Placeholder/real model prefab instantiated under this object on Bind.")]
        [SerializeField] GameObject m_ModelPrefab;

        [SerializeField] GameObject[] m_ModelPrefabs = new GameObject[PlayerState.ResourceCount];

        static readonly Color[] TypeColors =
        {
            new Color(0.25f, 0.25f, 0.28f), // Health — тёмный
            new Color(0.15f, 0.35f, 0.75f), // Food — синий
            new Color(0.20f, 0.75f, 0.55f), // Transport — бирюзовый
            new Color(0.95f, 0.80f, 0.20f), // Trade — жёлтый
            new Color(0.65f, 0.35f, 0.20f), // Repair — рыжий
            new Color(0.35f, 0.60f, 0.30f), // Sport — зелёный
            new Color(0.85f, 0.45f, 0.70f), // IT — розовый
        };

        GameObject m_ModelInstance;
        GameObject[] m_Slots;
        MeshRenderer[] m_Renderers;
        MaterialPropertyBlock m_Props;
        bool m_UsingCustomModel;
        PlayerState m_State;

        /// <summary>Instantiate the model prefab (once), apply tint and sync level slots.</summary>
        public void Bind(PlayerState state)
        {
            if (state == null)
                return;

            if (m_State != null)
                m_State.OnTrackLevelChanged -= OnLevelChanged;

            m_State = state;
            m_State.OnTrackLevelChanged += OnLevelChanged;

            EnsureModelInstance(state.EnterpriseType);
            ApplyTypeColor(state.EnterpriseType);
            ApplyLevel(state.TrackLevel);
        }

        void OnDestroy()
        {
            if (m_State != null)
                m_State.OnTrackLevelChanged -= OnLevelChanged;
        }

        void OnLevelChanged(int newLevel)
        {
            ApplyLevel(newLevel);
        }

        void EnsureModelInstance(PlayerState.ResourceType type)
        {
            if (m_ModelInstance != null)
                return;

            int idx = Mathf.Clamp((int)type, 0, PlayerState.ResourceCount - 1);
            GameObject prefab = (m_ModelPrefabs != null && idx < m_ModelPrefabs.Length && m_ModelPrefabs[idx] != null)
                ? m_ModelPrefabs[idx]
                : m_ModelPrefab;

            if (prefab == null)
                return;

            m_UsingCustomModel = prefab != m_ModelPrefab;
            m_ModelInstance = Instantiate(prefab, transform);
            m_ModelInstance.name = "ModelInstance";
            m_ModelInstance.transform.localPosition = Vector3.zero;
            m_Renderers = null;

            CacheSlots();
        }

        void CacheSlots()
        {
            m_Slots = new GameObject[PlayerState.MaxProductionLevel];
            var children = m_ModelInstance.GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < PlayerState.MaxProductionLevel; i++)
            {
                string slotName = $"Slot_{i + 1:00}"; // Slot_01 ... Slot_10
                foreach (var t in children)
                {
                    if (t.name == slotName)
                    {
                        m_Slots[i] = t.gameObject;
                        break;
                    }
                }
            }
        }

        public void ApplyLevel(int level)
        {
            if (m_Slots == null)
                return;

            int visibleCount = Mathf.Clamp(level, 1, PlayerState.MaxProductionLevel);
            for (int i = 0; i < m_Slots.Length; i++)
            {
                if (m_Slots[i] != null)
                    m_Slots[i].SetActive(i < visibleCount);
            }
        }

        public void ApplyTypeColor(PlayerState.ResourceType type)
        {
            EnsureModelInstance(type);
            if (m_UsingCustomModel)
                return;

            if (m_Renderers == null || m_Renderers.Length == 0)
                m_Renderers = GetComponentsInChildren<MeshRenderer>(true);
            if (m_Renderers == null || m_Renderers.Length == 0)
                return;

            int idx = Mathf.Clamp((int)type, 0, TypeColors.Length - 1);
            Color c = TypeColors[idx];

            if (m_Props == null)
                m_Props = new MaterialPropertyBlock();

            foreach (var r in m_Renderers)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Props);
                m_Props.SetColor("_BaseColor", c);
                m_Props.SetColor("_Color", c);
                r.SetPropertyBlock(m_Props);
            }
        }
    }
}