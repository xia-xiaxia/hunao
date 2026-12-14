using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class SceneDump
{
    public static void Dump()
    {
        string scenePath = "Assets/__RecoverTemp.unity";
        if (!File.Exists(Path.GetFullPath(scenePath)))
        {
            Debug.LogError("[Dump] recover scene missing: " + scenePath);
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        Debug.Log($"[Dump] opened {scenePath}, roots={scene.rootCount}, screen={Screen.width}x{Screen.height}");
        Canvas.ForceUpdateCanvases();

        foreach (GameObject root in scene.GetRootGameObjects())
            DumpGO(root, 0);

        EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>();
        if (eventSystem == null)
        {
            Debug.LogError("[Dump] NO EventSystem in scene");
            return;
        }

        Debug.Log($"[Dump] EventSystem={eventSystem.name} active={eventSystem.gameObject.activeInHierarchy} " +
                  $"enabled={eventSystem.enabled} current={(EventSystem.current != null ? EventSystem.current.name : "null")} " +
                  $"inputModule={(eventSystem.currentInputModule != null ? eventSystem.currentInputModule.GetType().Name : "null")}");

        Button[] buttons = Object.FindObjectsByType<Button>(FindObjectsSortMode.None);
        Debug.Log($"[Dump] buttons={buttons.Length}");
        foreach (Button button in buttons)
        {
            Canvas canvas = button.GetComponentInParent<Canvas>();
            Camera cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : (canvas.worldCamera != null ? canvas.worldCamera : Camera.main);

            RectTransform rt = button.GetComponent<RectTransform>();
            if (canvas == null || rt == null)
            {
                Debug.LogWarning($"[Dump] button {button.name} has no canvas/rect");
                continue;
            }

            Vector3 world = rt.TransformPoint(rt.rect.center);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, world);
            var ped = new PointerEventData(eventSystem) { position = screen };
            var results = new List<RaycastResult>();
            eventSystem.RaycastAll(ped, results);

            Debug.Log($"[Dump] BUTTON {button.name} interactable={button.interactable} enabled={button.enabled} " +
                      $"targetGraphic={(button.targetGraphic != null ? button.targetGraphic.name : "NULL")} " +
                      $"calls={button.onClick.GetPersistentEventCount()} screen={screen} canvas={canvas.name} " +
                      $"mode={canvas.renderMode} cam={(cam != null ? cam.name : "null")} hits={results.Count}");

            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                Object target = button.onClick.GetPersistentTarget(i);
                Debug.Log($"[Dump]   onClick[{i}] target={(target != null ? target.name + " (" + target.GetType().Name + ")" : "NULL")} " +
                          $"method={button.onClick.GetPersistentMethodName(i)}");
            }

            for (int i = 0; i < results.Count; i++)
            {
                RaycastResult r = results[i];
                Debug.Log($"[Dump]   hit[{i}] {r.gameObject.name} depth={r.depth} sortingOrder={r.sortingOrder}");
            }

            CanvasGroup group = button.GetComponentInParent<CanvasGroup>();
            if (group != null)
                Debug.Log($"[Dump]   CanvasGroup {group.name} alpha={group.alpha} interactable={group.interactable} blocksRaycasts={group.blocksRaycasts}");
        }
    }

    private static void DumpGO(GameObject go, int depth)
    {
        string pad = new string(' ', depth * 2);
        Debug.Log($"[Dump] {pad}GO {go.name} activeSelf={go.activeSelf} activeInHierarchy={go.activeInHierarchy} layer={go.layer}");

        Transform t = go.transform;
        Debug.Log($"[Dump] {pad}  pos={t.position} localPos={t.localPosition} localScale={t.localScale} parent={(t.parent != null ? t.parent.name : "null")}");

        RectTransform rt = t as RectTransform;
        if (rt != null)
            Debug.Log($"[Dump] {pad}  rect={rt.rect} sizeDelta={rt.sizeDelta} anchoredPos={rt.anchoredPosition} " +
                      $"anchorMin={rt.anchorMin} anchorMax={rt.anchorMax} pivot={rt.pivot}");

        foreach (Component c in go.GetComponents<Component>())
        {
            if (c == null)
            {
                Debug.LogError($"[Dump] {pad}  MISSING SCRIPT on {go.name}");
                continue;
            }

            Debug.Log($"[Dump] {pad}  comp {c.GetType().Name}");
        }

        Canvas canvas = go.GetComponent<Canvas>();
        if (canvas != null)
            Debug.Log($"[Dump] {pad}  CANVAS enabled={canvas.enabled} mode={canvas.renderMode} order={canvas.sortingOrder} " +
                      $"worldCamera={(canvas.worldCamera != null ? canvas.worldCamera.name : "null")} " +
                      $"overrideSorting={canvas.overrideSorting} scale={canvas.transform.localScale}");

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        if (scaler != null)
            Debug.Log($"[Dump] {pad}  SCALER mode={scaler.uiScaleMode} ref={scaler.referenceResolution} " +
                      $"match={scaler.matchWidthOrHeight} factor={scaler.scaleFactor}");

        GraphicRaycaster raycaster = go.GetComponent<GraphicRaycaster>();
        if (raycaster != null)
            Debug.Log($"[Dump] {pad}  GRAPHICRAYCASTER enabled={raycaster.enabled} ignoreReversed={raycaster.ignoreReversedGraphics}");

        CanvasGroup group = go.GetComponent<CanvasGroup>();
        if (group != null)
            Debug.Log($"[Dump] {pad}  CANVASGROUP alpha={group.alpha} interactable={group.interactable} blocksRaycasts={group.blocksRaycasts} ignoreParentGroups={group.ignoreParentGroups}");

        Image image = go.GetComponent<Image>();
        if (image != null)
            Debug.Log($"[Dump] {pad}  IMAGE sprite={(image.sprite != null ? image.sprite.name : "null")} color={image.color} " +
                      $"raycastTarget={image.raycastTarget} enabled={image.enabled} type={image.type}");

        Button button = go.GetComponent<Button>();
        if (button != null)
            Debug.Log($"[Dump] {pad}  BUTTON interactable={button.interactable} enabled={button.enabled}");

        StartButton startButton = go.GetComponent<StartButton>();
        if (startButton != null)
        {
            var so = new SerializedObject(startButton);
            SerializedProperty prop = so.FindProperty("canvasToShow");
            Object canvasRef = prop != null ? prop.objectReferenceValue : null;
            Debug.Log($"[Dump] {pad}  STARTBUTTON enabled={startButton.enabled} canvasToShow={(canvasRef != null ? canvasRef.name + " (" + canvasRef.GetType().Name + ")" : "NULL")}");
            if (canvasRef is Component canvasComponent)
                Debug.Log($"[Dump] {pad}    target activeSelf={canvasComponent.gameObject.activeSelf} " +
                          $"activeInHierarchy={canvasComponent.gameObject.activeInHierarchy} " +
                          $"localScale={canvasComponent.transform.localScale} " +
                          $"canvasEnabled={(canvasComponent as Canvas)?.enabled}");
        }

        foreach (Transform child in t)
            DumpGO(child.gameObject, depth + 1);
    }
}
