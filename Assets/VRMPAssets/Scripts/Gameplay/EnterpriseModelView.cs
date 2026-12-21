using UnityEngine;

namespace XRMultiplayer
{
    /// <summary>
    /// View-side visual for the enterprise model. Instantiates the assigned
    /// model prefab under its transform and tints it per
    /// <see cref="PlayerState.ResourceType"/> so enterprises are
    /// distinguishable until real per-type models are wired in.
    /// </summary>
    public class EnterpriseModelView : MonoBehaviour
    {
        [Header("Model")]
        [Tooltip("Placeholder/real model prefab instantiated under this object on Bind.")]
        [SerializeField] GameObject m_ModelPrefab;

        [SerializeField] GameObject[] m_ModelPrefabs = new GameObject[PlayerState.ResourceCount];

        static readonly Color[] TypeColors =
        {
            new Color(0.25f, 0.25f, 0.28f), // Coal — тёмный
            new Color(0.15f, 0.35f, 0.75f), // Oil — синий
            new Color(0.20f, 0.75f, 0.55f), // Gas — бирюзовый
            new Color(0.95f, 0.80f, 0.20f), // Gold — жёлтый
            new Color(0.65f, 0.35f, 0.20f), // IronOre — рыжий
            new Color(0.35f, 0.60f, 0.30f), // Timber — зелёный
            new Color(0.85f, 0.45f, 0.70f), // Agriculture — розовый
        };

        GameObject m_ModelInstance;
        MeshRenderer[] m_Renderers;
        MaterialPropertyBlock m_Props;
        bool m_UsingCustomModel;

        /// <summary>Instantiate the model prefab (once) and apply the type tint.</summary>
        public void Bind(PlayerState state)
        {
            if (state == null)
                return;
            EnsureModelInstance(state.EnterpriseType);
            ApplyTypeColor(state.EnterpriseType);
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
            // Prefab roots keep their authored local transform — reset position
            // so the model sits exactly at the ModelRoot pivot (its saved scene
            // offset would otherwise displace it metres away). Rotation/scale
            // stay as authored inside the model prefab.
            m_ModelInstance.transform.localPosition = Vector3.zero;
            m_Renderers = null; // re-collect to include the instance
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