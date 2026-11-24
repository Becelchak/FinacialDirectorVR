using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// One-shot builder: creates the Network Connect Panel prefab and places it
/// in the GameTable scene in front of the XR Origin spawn.
/// Run via: Tools/Build Network Connect Panel, or -executeMethod in batch mode.
/// </summary>
public static class NetworkConnectPanelBuilder
{
    const string k_PrefabPath = "Assets/VRMPAssets/Prefabs/UIPrefabs/Network Connect Panel.prefab";
    const string k_ScenePath = "Assets/Resources/Scenes/GameTable.unity";
    const string k_FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
    const string k_InputFieldPrefabPath = "Assets/VRMPAssets/Prefabs/UIPrefabs/XRI_InputField.prefab";

    [MenuItem("Tools/Build Network Connect Panel")]
    public static void Build()
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(k_FontPath);
        var inputFieldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_InputFieldPrefabPath);
        if (font == null || inputFieldPrefab == null)
        {
            Debug.LogError("[NetworkConnectPanelBuilder] Missing font or input field prefab.");
            return;
        }

        // --- Build prefab hierarchy ---
        var root = new GameObject("NetworkConnectPanel");

        var canvasGo = new GameObject("PanelCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(root.transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var canvasRect = (RectTransform)canvasGo.transform;
        canvasRect.sizeDelta = new Vector2(900f, 620f);
        canvasRect.localScale = Vector3.one * 0.001f; // ~0.9 x 0.62 m
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.dynamicPixelsPerUnit = 10f;

        // Background
        var bg = CreateImage("Background", canvasRect, font, new Color(0.04f, 0.05f, 0.09f, 0.92f));
        Stretch(bg.rectTransform);

        // Title
        var title = CreateText("Title", canvasRect, font, "NETWORK", 44, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.9f, 0.95f, 1f));
        var tr = title.rectTransform;
        tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1);
        tr.pivot = new Vector2(0.5f, 1);
        tr.anchoredPosition = new Vector2(0, -24);
        tr.sizeDelta = new Vector2(-40, 60);

        // Status
        var status = CreateText("Status", canvasRect, font, "State: None", 30, FontStyles.Normal, TextAlignmentOptions.Center, new Color(1f, 0.85f, 0.4f));
        var sr = status.rectTransform;
        sr.anchorMin = new Vector2(0, 1); sr.anchorMax = new Vector2(1, 1);
        sr.pivot = new Vector2(0.5f, 1);
        sr.anchoredPosition = new Vector2(0, -92);
        sr.sizeDelta = new Vector2(-40, 44);

        // Connect group (IP row + Host/Join buttons)
        var groupGo = new GameObject("ConnectGroup", typeof(RectTransform));
        groupGo.transform.SetParent(canvasRect, false);
        var gr = (RectTransform)groupGo.transform;
        Stretch(gr);

        // IP label
        var ipLabel = CreateText("IpLabel", gr, font, "Host IP:", 30, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, Color.white);
        var ilr = ipLabel.rectTransform;
        ilr.anchorMin = new Vector2(0, 1); ilr.anchorMax = new Vector2(0, 1);
        ilr.pivot = new Vector2(0, 1);
        ilr.anchoredPosition = new Vector2(40, -180);
        ilr.sizeDelta = new Vector2(160, 56);

        // IP input field (template prefab with spatial keyboard support)
        var ipInput = (GameObject)PrefabUtility.InstantiatePrefab(inputFieldPrefab, gr);
        ipInput.name = "IpInput";
        var iir = (RectTransform)ipInput.transform;
        iir.anchorMin = new Vector2(0, 1); iir.anchorMax = new Vector2(0, 1);
        iir.pivot = new Vector2(0, 1);
        iir.anchoredPosition = new Vector2(210, -172);
        iir.sizeDelta = new Vector2(420, 64);
        iir.localScale = Vector3.one;
        var ipField = ipInput.GetComponentInChildren<TMP_InputField>(true);
        if (ipField != null)
            ipField.characterLimit = 64;

        // Buttons
        var hostBtn = CreateButton("HostButton", gr, font, "HOST", new Color(0.15f, 0.6f, 0.25f));
        PlaceButton(hostBtn.GetComponent<RectTransform>(), new Vector2(40, -260), new Vector2(240, 80));
        var joinBtn = CreateButton("JoinButton", gr, font, "JOIN", new Color(0.15f, 0.35f, 0.75f));
        PlaceButton(joinBtn.GetComponent<RectTransform>(), new Vector2(310, -260), new Vector2(240, 80));
        var discBtn = CreateButton("DisconnectButton", canvasRect, font, "DISCONNECT", new Color(0.7f, 0.2f, 0.2f));
        PlaceButton(discBtn.GetComponent<RectTransform>(), new Vector2(-120, -260), new Vector2(240, 80));
        discBtn.SetActive(false);

        // Wire component
        var panel = root.AddComponent<XRMultiplayer.NetworkConnectPanel>();
        var so = new SerializedObject(panel);
        so.FindProperty("m_StatusText").objectReferenceValue = status;
        so.FindProperty("m_IpInput").objectReferenceValue = ipField;
        so.FindProperty("m_ConnectGroup").objectReferenceValue = groupGo;
        so.FindProperty("m_HostButton").objectReferenceValue = hostBtn.GetComponent<Button>();
        so.FindProperty("m_JoinButton").objectReferenceValue = joinBtn.GetComponent<Button>();
        so.FindProperty("m_DisconnectButton").objectReferenceValue = discBtn.GetComponent<Button>();
        so.ApplyModifiedPropertiesWithoutUndo();

        // Save prefab
        Directory.CreateDirectory(Path.GetDirectoryName(k_PrefabPath));
        PrefabUtility.SaveAsPrefabAsset(root, k_PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();

        // --- Place in GameTable scene ---
        var scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
        var existing = GameObject.Find("NetworkConnectPanel");
        if (existing != null)
            Object.DestroyImmediate(existing);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_PrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        instance.name = "NetworkConnectPanel";
        // XR Origin spawns at (5, 0, 5) facing +Z — panel goes ~0.9 m in front of it.
        instance.transform.position = new Vector3(5f, 1.55f, 5.9f);
        instance.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // face the player at origin

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("[NetworkConnectPanelBuilder] Prefab created and placed in GameTable scene.");
    }

    static Image CreateImage(string name, Transform parent, TMP_FontAsset font, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static TMP_Text CreateText(string name, Transform parent, TMP_FontAsset font, string text, int size, FontStyles style, TextAlignmentOptions align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }

    static GameObject CreateButton(string name, Transform parent, TMP_FontAsset font, string label, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        var btn = go.GetComponent<Button>();
        var colors = btn.colors;
        colors.highlightedColor = color * 1.25f;
        colors.pressedColor = color * 0.8f;
        btn.colors = colors;

        var txt = CreateText("Label", go.transform, font, label, 32, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        Stretch(txt.rectTransform);
        return go;
    }

    static void PlaceButton(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
