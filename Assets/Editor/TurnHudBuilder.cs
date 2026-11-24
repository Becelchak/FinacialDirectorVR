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

        // Personal HUD — world-space canvas following the camera.
        var hudGO = EnsureHudObject("TurnHud", followCamera: true, handleInput: true, showOnlyOnTurn: true);
        hudGO.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        hudGO.transform.localScale = Vector3.one * 0.0012f;

        // Shared table HUD — floats above the table, rotates via TableHudBillboard.
        var tableHudGO = EnsureHudObject("TurnTableHud", followCamera: false, handleInput: false, showOnlyOnTurn: false);
        tableHudGO.transform.SetPositionAndRotation(
            new Vector3(5.27f, 1.7f, 8.61f), Quaternion.Euler(0f, 180f, 0f));
        tableHudGO.transform.localScale = Vector3.one * 0.0016f;
        if (tableHudGO.GetComponent<TableHudBillboard>() == null)
            Undo.AddComponent<TableHudBillboard>(tableHudGO);

        WireEndTurnAction(hudGO);

        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[TurnHudBuilder] uGUI turn HUD setup complete. Save the scene to keep changes.");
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

        // Canvas setup — same recipe as the working "World Space Canvas".
        var canvas = go.GetComponent<Canvas>();
        if (canvas == null)
            canvas = Undo.AddComponent<Canvas>(go);
        canvas.renderMode = RenderMode.WorldSpace;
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
