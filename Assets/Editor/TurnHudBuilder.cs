using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;
using XRMultiplayer;
using UnityEngine.XR.Interaction.Toolkit.UI;
using System.Linq;

/// <summary>
/// One-click setup for the turn-based game HUD (uGUI version):
/// creates a world-space "TurnHud" canvas that follows the local player's camera
/// and a shared "TurnTableHud" canvas floating above the table, both bound to
/// <see cref="TurnManager"/> via <see cref="TurnHudUGUI"/>.
/// Also ensures the TurnManager NetworkObject exists in the scene.
/// </summary>
public static class TurnHudBuilder
{
    [MenuItem("Tools/Build Turn HUD (uGUI)")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();

        // TurnManager network object.
        var tmGO = GameObject.Find("TurnManager");
        if (tmGO == null)
        {
            tmGO = new GameObject("TurnManager");
            Undo.RegisterCreatedObjectUndo(tmGO, "Create TurnManager");
        }
        if (tmGO.GetComponent<NetworkObject>() == null)
            Undo.AddComponent<NetworkObject>(tmGO);
        if (tmGO.GetComponent<TurnManager>() == null)
            Undo.AddComponent<TurnManager>(tmGO);
        EnsureSessionOwnerOwnership(tmGO);

        // GameActionManager — host-side dispatcher for player actions (RequestActionRpc pattern).
        var gamGO = GameObject.Find("GameActionManager");
        if (gamGO == null)
        {
            gamGO = new GameObject("GameActionManager");
            Undo.RegisterCreatedObjectUndo(gamGO, "Create GameActionManager");
        }
        if (gamGO.GetComponent<NetworkObject>() == null)
            Undo.AddComponent<NetworkObject>(gamGO);
        if (gamGO.GetComponent<GameActionManager>() == null)
            Undo.AddComponent<GameActionManager>(gamGO);
        EnsureSessionOwnerOwnership(gamGO);

        // Bank + Market — host-owned economy singletons.
        EnsureNetworkSingleton("BankManager", typeof(BankManager));
        EnsureNetworkSingleton("MarketManager", typeof(MarketManager));

        // EnterpriseDisplayManager — spawns per-player enterprise displays.
        var edmGO = GameObject.Find("EnterpriseDisplayManager");
        if (edmGO == null)
        {
            edmGO = new GameObject("EnterpriseDisplayManager");
            Undo.RegisterCreatedObjectUndo(edmGO, "Create EnterpriseDisplayManager");
        }
        if (edmGO.GetComponent<NetworkObject>() == null)
            Undo.AddComponent<NetworkObject>(edmGO);
        var edm = edmGO.GetComponent<EnterpriseDisplayManager>();
        if (edm == null)
            edm = Undo.AddComponent<EnterpriseDisplayManager>(edmGO);
        EnsureSessionOwnerOwnership(edmGO);

        // Wire the display prefab + register it in the NetworkManager prefab list.
        var displayPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Prefabs/UI/EnterpriseDisplay.prefab");
        if (displayPrefab != null)
        {
            EnsureDisplayPrefabComponents(displayPrefab);

            var edmSo = new SerializedObject(edm);
            var prefabProp = edmSo.FindProperty("m_DisplayPrefab");
            if (prefabProp != null && prefabProp.objectReferenceValue != displayPrefab)
            {
                prefabProp.objectReferenceValue = displayPrefab;
                edmSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(edm);
            }
            EnsurePrefabRegistered(displayPrefab);
        }
        else
        {
            Debug.LogWarning("[TurnHudBuilder] EnterpriseDisplay.prefab not found at " +
                             "Assets/Resources/Prefabs/UI/ — display spawning will be disabled.");
        }

        // Exchange display — second per-player panel (trade window, left side).
        var exchangePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Resources/Prefabs/UI/ExchangeDisplay.prefab");
        if (exchangePrefab != null)
        {
            EnsureExchangeDisplayPrefab(exchangePrefab);

            var edmSo2 = new SerializedObject(edm);
            var exProp = edmSo2.FindProperty("m_ExchangeDisplayPrefab");
            if (exProp != null && exProp.objectReferenceValue != exchangePrefab)
            {
                exProp.objectReferenceValue = exchangePrefab;
                edmSo2.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(edm);
            }
            EnsurePrefabRegistered(exchangePrefab);
        }

        // GameEndManager — host-side victory detection + replicated result.
        EnsureNetworkSingleton("GameEndManager", typeof(GameEndManager));

        // Personal HUD — world-space canvas following the camera.
        var hudGO = EnsureHudObject("TurnHud", followCamera: true, handleInput: true, showOnlyOnTurn: true);
        hudGO.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        hudGO.transform.localScale = Vector3.one; // ScreenSpaceOverlay — no world scale

        // Personal resources panel — prefab instance, camera-follow via CameraFollowHud.
        EnsurePlayerResourcesPanel();

        // PlayerState on the player prefab — serialized tuning values in inspector.
        EnsurePlayerStateOnPlayerPrefab();

        // Exchange price board at the table center (BurseTableHud).
        EnsureMarketBoard();

        // Game-over results panel — local camera-follow window.
        EnsureGameOverPanel();

        WireEndTurnAction(hudGO);

        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[TurnHudBuilder] uGUI turn HUD setup complete. Save the scene to keep changes.");
    }

    /// <summary>
    /// Adds the view scripts to the EnterpriseDisplay prefab asset if missing:
    /// EnterpriseDisplay on the root, EnterprisePanelView under PanelRoot,
    /// EnterpriseModelView under ModelRoot.
    /// </summary>
    static void EnsureDisplayPrefabComponents(GameObject prefab)
    {
        const string path = "Assets/Resources/Prefabs/UI/EnterpriseDisplay.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            bool dirty = false;

            if (root.GetComponent<EnterpriseDisplay>() == null)
            {
                Undo.AddComponent<EnterpriseDisplay>(root);
                dirty = true;
            }

            var panelRoot = FindDeepChild(root.transform, "PanelRoot");
            if (panelRoot != null && panelRoot.GetComponentInChildren<EnterprisePanelView>(true) == null)
            {
                var panel = FindDeepChild(panelRoot, "Panel") ?? panelRoot;
                Undo.AddComponent<EnterprisePanelView>(panel.gameObject);
                dirty = true;
            }

            var modelRoot = FindDeepChild(root.transform, "ModelRoot");
            EnterpriseModelView modelView = null;
            if (modelRoot != null)
            {
                modelView = modelRoot.GetComponentInChildren<EnterpriseModelView>(true);
                if (modelView == null)
                {
                    modelView = Undo.AddComponent<EnterpriseModelView>(modelRoot.gameObject);
                    dirty = true;
                }

                // Wire the placeholder facility prefab.
                var facility = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Resources/Objects/Facilities/Facility test.prefab");
                if (facility != null)
                {
                    var mvSo = new SerializedObject(modelView);
                    var mp = mvSo.FindProperty("m_ModelPrefab");
                    if (mp != null && mp.objectReferenceValue != facility)
                    {
                        mp.objectReferenceValue = facility;
                        mvSo.ApplyModifiedPropertiesWithoutUndo();
                        dirty = true;
                    }
                }
            }

            // Exchange panel — designer adds an "ExchangePanelRoot" child with
            // the trade UI; the view script binds rows by element name.
            var exchangeRoot = FindDeepChild(root.transform, "ExchangePanelRoot");
            if (exchangeRoot != null &&
                exchangeRoot.GetComponentInChildren<ExchangePanelView>(true) == null)
            {
                var target = FindDeepChild(exchangeRoot, "Panel") ?? exchangeRoot;
                Undo.AddComponent<ExchangePanelView>(target.gameObject);
                dirty = true;
            }

            // ProduceButton — clone of UpgradeButton, mirrored to the other side.
            var panelT = FindDeepChild(root.transform, "Panel");
            if (panelT != null && FindDeepChild(panelT, "ProduceButton") == null)
            {
                var upgradeBtn = FindDeepChild(panelT, "UpgradeButton");
                if (upgradeBtn != null)
                {
                    var produceGO = Object.Instantiate(upgradeBtn.gameObject, panelT);
                    produceGO.name = "ProduceButton";
                    var prt = produceGO.GetComponent<RectTransform>();
                    var urt = upgradeBtn.GetComponent<RectTransform>();
                    if (prt != null && urt != null)
                        prt.anchoredPosition = new Vector2(-urt.anchoredPosition.x, urt.anchoredPosition.y);
                    var label = produceGO.GetComponentInChildren<TMPro.TMP_Text>(true);
                    if (label != null)
                        label.text = "Произвести";
                    dirty = true;
                }
            }

            if (dirty)
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("[TurnHudBuilder] EnterpriseDisplay.prefab: view scripts added.");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Prepares ExchangeDisplay.prefab for spawning: EnterpriseDisplay on the
    /// root (placement/binding/turn gating), left-side panel offset, no model
    /// prefab (the exchange window has no 3D model), ExchangePanelView ensured.
    /// </summary>
    static void EnsureExchangeDisplayPrefab(GameObject prefab)
    {
        const string path = "Assets/Resources/Prefabs/UI/ExchangeDisplay.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            bool dirty = false;

            var display = root.GetComponent<EnterpriseDisplay>();
            if (display == null)
            {
                display = root.AddComponent<EnterpriseDisplay>();
                dirty = true;
            }

            // Left-side seat-local offset — mirror of the enterprise panel.
            var dSo = new SerializedObject(display);
            var off = dSo.FindProperty("m_PanelOffset");
            if (off != null && off.vector3Value != new Vector3(-1.1f, 1.0f, 0.2f))
            {
                off.vector3Value = new Vector3(-1.1f, 1.0f, 0.2f);
                dSo.ApplyModifiedPropertiesWithoutUndo();
                dirty = true;
            }

            // Exchange window has no 3D model — prevent duplicate facility spawn.
            var modelView = root.GetComponentInChildren<EnterpriseModelView>(true);
            if (modelView != null)
            {
                var mvSo = new SerializedObject(modelView);
                var mp = mvSo.FindProperty("m_ModelPrefab");
                if (mp != null && mp.objectReferenceValue != null)
                {
                    mp.objectReferenceValue = null;
                    mvSo.ApplyModifiedPropertiesWithoutUndo();
                    dirty = true;
                }
            }

            var panelRoot = FindDeepChild(root.transform, "PanelRoot");
            if (panelRoot != null &&
                panelRoot.GetComponentInChildren<ExchangePanelView>(true) == null)
            {
                var panel = FindDeepChild(panelRoot, "Panel") ?? panelRoot;
                Undo.AddComponent<ExchangePanelView>(panel.gameObject);
                dirty = true;
            }

            if (dirty)
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("[TurnHudBuilder] ExchangeDisplay.prefab prepared for spawning.");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// Creates GameOverPanel.prefab (world-space canvas + camera-follow +
    /// <see cref="GameOverView"/>) if missing and places an instance in the
    /// scene. Local-only UI — shows winner and final stats on game over.
    /// </summary>
    static void EnsureGameOverPanel()
    {
        const string prefabPath = "Assets/Resources/Prefabs/UI/GameOverPanel.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

        if (prefab == null)
        {
            var root = new GameObject("GameOverPanel", typeof(RectTransform));
            try
            {
                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 |
                    AdditionalCanvasShaderChannels.TexCoord2 |
                    AdditionalCanvasShaderChannels.Normal |
                    AdditionalCanvasShaderChannels.Tangent;
                root.AddComponent<CanvasScaler>();
                root.AddComponent<GraphicRaycaster>();
                root.AddComponent<TrackedDeviceGraphicRaycaster>();

                // Center of view — the panel is the focus at game end.
                var follower = root.AddComponent<CameraFollowHud>();
                var fso = new SerializedObject(follower);
                var foff = fso.FindProperty("m_LocalOffset");
                if (foff != null)
                {
                    foff.vector3Value = new Vector3(0f, 0.05f, 0.9f);
                    fso.ApplyModifiedPropertiesWithoutUndo();
                }

                var view = root.AddComponent<GameOverView>();

                // Card panel — hidden until game over.
                var cardGO = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                var card = cardGO.transform;
                card.SetParent(root.transform, false);
                var crt = cardGO.GetComponent<RectTransform>();
                crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.sizeDelta = new Vector2(1150f, 760f);
                crt.anchoredPosition = Vector2.zero;
                cardGO.GetComponent<Image>().color = new Color(0.07f, 0.07f, 0.09f, 0.95f);
                cardGO.SetActive(false);

                CreateTMP(card, "TitleLabel",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(30f, -90f), new Vector2(-30f, -20f),
                    TextAlignmentOptions.Center, 64f, "ИГРА ОКОНЧЕНА")
                    .GetComponent<TMP_Text>().color = new Color(1f, 0.85f, 0.4f);

                CreateTMP(card, "WinnerLabel",
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(30f, -160f), new Vector2(-30f, -100f),
                    TextAlignmentOptions.Center, 48f, "Победитель: —")
                    .GetComponent<TMP_Text>().color = new Color(0.55f, 0.9f, 0.55f);

                var stats = CreateTMP(card, "StatsLabel",
                    new Vector2(0f, 0f), new Vector2(1f, 1f),
                    new Vector2(30f, 20f), new Vector2(-30f, -180f),
                    TextAlignmentOptions.TopLeft, 34f, "");
                stats.GetComponent<TMP_Text>().enableWordWrapping = true;

                // Wire view references.
                var vso = new SerializedObject(view);
                void SetRef(string prop, Object value)
                {
                    var p = vso.FindProperty(prop);
                    if (p != null) p.objectReferenceValue = value;
                }
                SetRef("m_Panel", cardGO);
                SetRef("m_TitleLabel", card.Find("TitleLabel")?.GetComponent<TMP_Text>());
                SetRef("m_WinnerLabel", card.Find("WinnerLabel")?.GetComponent<TMP_Text>());
                SetRef("m_StatsLabel", stats.GetComponent<TMP_Text>());
                vso.ApplyModifiedPropertiesWithoutUndo();

                prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        if (prefab == null)
        {
            Debug.LogWarning("[TurnHudBuilder] Failed to create GameOverPanel.prefab.");
            return;
        }

        if (GameObject.Find("GameOverPanel") != null)
            return;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Create GameOverPanel");
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        go.transform.localScale = Vector3.one * 0.0012f;
    }

    /// <summary>
    /// Places a PlayerResources.prefab instance in the scene and ensures the
    /// prefab carries a CameraFollowHud (personal HUD, no networking).
    /// </summary>
    static void EnsurePlayerResourcesPanel()
    {
        const string prefabPath = "Assets/Resources/Prefabs/UI/PlayerResources.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("[TurnHudBuilder] PlayerResources.prefab not found at " + prefabPath +
                             " — resources panel will be missing.");
            return;
        }

        // Convert the prefab to a screen-space overlay panel (right-middle
        // anchor by default — adjust in the prefab inspector as needed).
        var contents = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var canvas = contents.GetComponent<Canvas>();
            if (canvas != null)
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var follower = contents.GetComponent<CameraFollowHud>();
            if (follower != null)
                Object.DestroyImmediate(follower);

            contents.transform.localScale = Vector3.one;

            var resPanel = FindDeepChild(contents.transform, "Resources panel");
            if (resPanel != null)
            {
                var rt = resPanel.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
                    rt.pivot = new Vector2(1f, 0.5f);
                    rt.anchoredPosition = new Vector2(-40f, 0f);
                }
            }

            PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }

        if (GameObject.Find("PlayerResources") != null)
            return;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Create PlayerResources");
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        go.transform.localScale = Vector3.one;
    }

    /// <summary>
    /// Adds <see cref="MarketBoardView"/> to the shared exchange board object
    /// ("BurseTableHud") if present in the scene.
    /// </summary>
    static void EnsureMarketBoard()
    {
        var board = GameObject.Find("BurseTableHud");
        if (board == null)
        {
            Debug.LogWarning("[TurnHudBuilder] BurseTableHud not found in scene — " +
                             "exchange price board will be missing.");
            return;
        }
        if (board.GetComponent<MarketBoardView>() == null)
            Undo.AddComponent<MarketBoardView>(board);
    }

    /// <summary>
    /// Adds <see cref="PlayerState"/> to the networked player prefab so its
    /// serialized tuning values (starting conditions, production costs, upgrade
    /// price) are editable in the prefab inspector instead of code defaults.
    /// Values are only written when the component is first added — later
    /// designer tweaks in the inspector are preserved.
    /// </summary>
    static void EnsurePlayerStateOnPlayerPrefab()
    {
        const string prefabPath = "Assets/VRMPAssets/Prefabs/PlayerPrefabs/XRI_Network_Player_Avatar.prefab";
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            if (root.GetComponent<PlayerState>() != null)
                return;

            var ps = root.AddComponent<PlayerState>();
            var so = new SerializedObject(ps);
            void SetInt(string prop, int value)
            {
                var p = so.FindProperty(prop);
                if (p != null) p.intValue = value;
            }
            // Mirrors the current code defaults in PlayerState.
            SetInt("m_StartingMoneyMin", 400);
            SetInt("m_StartingMoneyMax", 800);
            SetInt("m_ResourceCostMin", 50);
            SetInt("m_ResourceCostMax", 150);
            SetInt("m_OutputMin", 750);
            SetInt("m_OutputMax", 1000);
            SetInt("m_StartingResourceAmount", 50);
            SetInt("m_UpgradeCostPerLevel", 300);
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Debug.Log("[TurnHudBuilder] PlayerState added to XRI_Network_Player_Avatar.prefab " +
                      "with default tuning values — edit them in the prefab inspector.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static Transform FindDeepChild(Transform root, string name)
    {
        if (string.Equals(root.name.Trim(), name.Trim(), System.StringComparison.Ordinal))
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var found = FindDeepChild(root.GetChild(i), name);
            if (found != null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// Registers a spawnable prefab with the scene NetworkManager via a dedicated
    /// NetworkPrefabsList asset (NGO 2.x format).
    /// </summary>
    static void EnsurePrefabRegistered(GameObject prefab)
    {
        var nm = Object.FindAnyObjectByType<NetworkManager>();
        if (nm == null || nm.NetworkConfig == null)
        {
            Debug.LogWarning("[TurnHudBuilder] NetworkManager not found — prefab not registered.");
            return;
        }

        const string folderPath = "Assets/VRMPAssets/Prefabs/NetworkedPrefabs/Gameplay";
        const string listPath = folderPath + "/_GameplayNetworkPrefabsList.asset";
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(listPath);
        if (list == null)
        {
            if (!AssetDatabase.IsValidFolder(folderPath))
            {
                const string parentPath = "Assets/VRMPAssets/Prefabs/NetworkedPrefabs";
                if (!AssetDatabase.IsValidFolder(parentPath))
                    AssetDatabase.CreateFolder("Assets/VRMPAssets/Prefabs", "NetworkedPrefabs");
                AssetDatabase.CreateFolder(parentPath, "Gameplay");
            }
            list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(list, listPath);
        }

        bool hasPrefab = false;
        foreach (var p in list.PrefabList)
            if (p != null && p.Prefab == prefab) { hasPrefab = true; break; }
        if (!hasPrefab)
        {
            list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
        }

        // Link the list asset into NetworkManager's config. The serialized field
        // is m_NetworkConfig (NetworkConfig: is a legacy/read-only mirror).
        var so = new SerializedObject(nm);
        var listsProp = so.FindProperty("m_NetworkConfig.Prefabs.NetworkPrefabsLists") ??
                        so.FindProperty("NetworkConfig.Prefabs.NetworkPrefabsLists");
        if (listsProp == null)
        {
            Debug.LogWarning("[TurnHudBuilder] NetworkConfig.Prefabs.NetworkPrefabsLists not found — " +
                             "add _GameplayNetworkPrefabsList manually in the NetworkManager inspector.");
            return;
        }

        bool linked = false;
        for (int i = 0; i < listsProp.arraySize; i++)
            if (listsProp.GetArrayElementAtIndex(i).objectReferenceValue == list)
            { linked = true; break; }

        if (!linked)
        {
            int idx = listsProp.arraySize;
            listsProp.InsertArrayElementAtIndex(idx);
            listsProp.GetArrayElementAtIndex(idx).objectReferenceValue = list;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(nm);
        }
    }

    static void EnsureNetworkSingleton(string name, System.Type behaviourType)
    {
        var go = GameObject.Find(name);
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        }
        if (go.GetComponent<NetworkObject>() == null)
            Undo.AddComponent<NetworkObject>(go);
        if (go.GetComponent(behaviourType) == null)
            Undo.AddComponent(go, behaviourType);
        EnsureSessionOwnerOwnership(go);
    }

    /// <summary>
    /// In Distributed Authority topology NGO distributes ownership of scene
    /// NetworkObjects across clients by default (OwnershipStatus.Distributable).
    /// Game singletons must stay owned by the session owner (host) so that
    /// [Rpc(SendTo.Owner)] requests and owner-write NetworkVariables work.
    /// </summary>
    static void EnsureSessionOwnerOwnership(GameObject go)
    {
        var ngo = go.GetComponent<NetworkObject>();
        if (ngo == null)
            return;

        var so = new SerializedObject(ngo);
        var prop = so.FindProperty("Ownership");
        if (prop == null)
            return;

        int sessionOwner = (int)NetworkObject.OwnershipStatus.SessionOwner;
        if (prop.intValue != sessionOwner)
        {
            prop.intValue = sessionOwner;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ngo);
        }
    }

    static GameObject EnsureHudObject(string name, bool followCamera, bool handleInput, bool showOnlyOnTurn)
    {
        var go = GameObject.Find(name);
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        }

        // Strip legacy UI Toolkit components.
        foreach (var c in go.GetComponents<Component>())
        {
            if (c == null) continue;
            var typeName = c.GetType().Name;
            if (typeName == "UIDocument" || typeName == "XRUIToolkitManager" ||
                c is TurnHudController)
            {
                Undo.DestroyObjectImmediate(c);
            }
        }

        // Canvas setup — personal HUDs render as a screen-space overlay
        // (same technique as the XR Interaction Simulator control panels).
        var canvas = go.GetComponent<Canvas>();
        if (canvas == null)
            canvas = Undo.AddComponent<Canvas>(go);
        canvas.renderMode = followCamera ? RenderMode.ScreenSpaceOverlay : RenderMode.WorldSpace;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 |
            AdditionalCanvasShaderChannels.TexCoord2 |
            AdditionalCanvasShaderChannels.Normal |
            AdditionalCanvasShaderChannels.Tangent;

        if (go.GetComponent<CanvasScaler>() == null)
            Undo.AddComponent<CanvasScaler>(go);
        if (go.GetComponent<GraphicRaycaster>() == null)
            Undo.AddComponent<GraphicRaycaster>(go);
        if (go.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
            Undo.AddComponent<TrackedDeviceGraphicRaycaster>(go);

        // Panel + content.
        var panel = FindChild(go.transform, "HudPanel");
        if (panel == null)
            panel = BuildPanel(go.transform);

        var ctrl = go.GetComponent<TurnHudUGUI>();
        if (ctrl == null)
            ctrl = Undo.AddComponent<TurnHudUGUI>(go);
        ctrl.followCamera = followCamera;
        ctrl.handleEndTurnInput = handleInput;
        ctrl.showOnlyOnLocalTurn = showOnlyOnTurn;
        ctrl.turnLabel = FindTMP(panel, "TurnLabel");
        ctrl.hintRoot = FindGO(panel, "HintRoot");
        ctrl.endTurnButton = FindButton(panel, "EndTurnButton");

        // Overlay HUDs are anchored to the screen, not the camera —
        // CameraFollowHud is only for world-space panels.
        var follower = go.GetComponent<CameraFollowHud>();
        if (follower != null)
            Undo.DestroyObjectImmediate(follower);

        if (followCamera && panel != null)
        {
            // Top-center anchor — adjust in the scene/prefab as needed.
            var prt = panel.GetComponent<RectTransform>();
            if (prt != null)
            {
                prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1f);
                prt.pivot = new Vector2(0.5f, 1f);
                prt.anchoredPosition = new Vector2(0f, -20f);
            }
        }

        return go;
    }

    static Transform BuildPanel(Transform parent)
    {
        var panelGO = new GameObject("HudPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        Undo.RegisterCreatedObjectUndo(panelGO, "Create HudPanel");
        var panel = panelGO.transform;
        panel.SetParent(parent, false);

        var rt = panelGO.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(1000f, 180f);
        rt.anchoredPosition = Vector2.zero;

        var img = panelGO.GetComponent<Image>();
        img.color = new Color(0.08f, 0.08f, 0.10f, 0.88f);
        img.raycastTarget = true;

        // Turn label — left area.
        var turnLabelGO = CreateTMP(panel, "TurnLabel",
            new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(30f, 0f), new Vector2(560f, 0f),
            TextAlignmentOptions.MidlineLeft, 56f, "Ход: —");

        // Hint — middle area, hidden by default.
        var hintGO = CreateTMP(panel, "HintRoot",
            new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(580f, 0f), new Vector2(800f, 0f),
            TextAlignmentOptions.MidlineLeft, 44f, "Ваш ход");
        hintGO.GetComponent<TMP_Text>().color = new Color(0.55f, 0.86f, 0.55f);
        hintGO.SetActive(false);

        // End Turn button — right side.
        var btnGO = new GameObject("EndTurnButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        Undo.RegisterCreatedObjectUndo(btnGO, "Create EndTurnButton");
        var brt = btnGO.GetComponent<RectTransform>();
        brt.SetParent(panel, false);
        brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
        brt.pivot = new Vector2(1f, 0.5f);
        brt.sizeDelta = new Vector2(220f, 100f);
        brt.anchoredPosition = new Vector2(-20f, 0f);

        var btnImg = btnGO.GetComponent<Image>();
        btnImg.color = new Color(0.24f, 0.55f, 0.31f, 1f);

        var btnLabel = CreateTMP(brt, "Label",
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            TextAlignmentOptions.Center, 44f, "ЗАВЕРШИТЬ ХОД");
        btnLabel.GetComponent<RectTransform>().offsetMin = new Vector2(6f, 6f);
        btnLabel.GetComponent<RectTransform>().offsetMax = new Vector2(-6f, -6f);

        btnGO.SetActive(false); // shown only on local turn

        return panel;
    }

    static GameObject CreateTMP(Transform parent, string name,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
        TextAlignmentOptions alignment, float fontSize, string text)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = alignment;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        tmp.enableAutoSizing = false;
        if (TMP_Settings.defaultFontAsset != null)
            tmp.font = TMP_Settings.defaultFontAsset;
        return go;
    }

    static void WireEndTurnAction(GameObject hudGO)
    {
        var ctrl = hudGO.GetComponent<TurnHudUGUI>();
        if (ctrl == null || ctrl.handleEndTurnInput == false) return;

        var endTurnRef = AssetDatabase
            .LoadAllAssetsAtPath("Assets/VRMPAssets/TouchpadTouchActions.inputactions")
            .OfType<UnityEngine.InputSystem.InputActionReference>()
            .FirstOrDefault(r => r.action != null && r.action.name == "EndTurn");
        if (endTurnRef != null)
            ctrl.endTurnAction = endTurnRef;
        else
            Debug.LogWarning("[TurnHudBuilder] 'EndTurn' action not found in TouchpadTouchActions.inputactions.");
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform child in parent)
            if (child.name == name) return child;
        return null;
    }

    static GameObject FindGO(Transform parent, string name)
    {
        var t = FindChild(parent, name);
        return t != null ? t.gameObject : null;
    }

    static TMP_Text FindTMP(Transform parent, string name)
    {
        var go = FindGO(parent, name);
        return go != null ? go.GetComponent<TMP_Text>() : null;
    }

    static Button FindButton(Transform parent, string name)
    {
        var go = FindGO(parent, name);
        return go != null ? go.GetComponent<Button>() : null;
    }
}
