using System;
using Kinel.VideoPlayer.V3.Udon.System;
using Kinel.VideoPlayer.V3.Udon.System.Component;
using la.niri.kinel.hanson;
using TMPro;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.Udon;

namespace Nirila.C109.Editor
{
    public static class SketchSceneBuilder
    {
        private const string PlayerPrefab = "Packages/la.niri.videoplayer/v3/KineLVideoPlayer-v3.prefab";
        private const string Template = "Packages/com.vrchat.worlds/Editor/VRCSDK/SDK3/VRCDefaultWorldScene.unity";
        private const string Output = "Assets/C109/SketchScenes";
        private static readonly Color Panel = new Color32(17, 32, 53, 250);
        private static readonly Color Control = new Color32(39, 68, 99, 255);
        private static readonly Color Accent = new Color32(99, 205, 255, 255);
        private static readonly Color Ink = new Color32(240, 249, 255, 255);
        private static readonly Color Muted = new Color32(165, 196, 217, 255);

        [MenuItem("Tools/C109/Create sketch player scene")]
        public static void CreateDemo()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (prefab == null) throw new InvalidOperationException("Install KineLVideoPlayer v3.4.3.");
            UdonSharpCompilerV1.CompileSync();
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError() ||
                UdonSharpProgramAsset.GetProgramAssetForClass(typeof(C109SketchControls)) == null)
                throw new InvalidOperationException("Compile the supplied C109SketchControls UdonSharp program first.");
            if (!AssetDatabase.IsValidFolder("Assets/C109")) AssetDatabase.CreateFolder("Assets", "C109");
            if (!AssetDatabase.IsValidFolder(Output)) AssetDatabase.CreateFolder("Assets/C109", "SketchScenes");
            string path = AssetDatabase.GenerateUniqueAssetPath(Output + "/C109SketchPlayers.unity");
            if (!AssetDatabase.CopyAsset(Template, path))
                throw new InvalidOperationException("Could not copy the VRChat default world scene.");

            // Additive editing preserves unsaved work. Close only our generated scene.
            Scene old = SceneManager.GetActiveScene();
            Scene scene = default;
            bool saved = false;
            try
            {
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                var source = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                source.transform.position = new Vector3(.36f, .76f, 3.0f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(source.transform);
                var player = source.GetComponentInChildren<KinelPlayerController>(true);
                var audio = source.GetComponentInChildren<KinelAudioManager>(true);
                var shape = source.GetComponentInChildren<VRC_UiShape>(true);
                if (player == null || audio == null || shape == null)
                    throw new InvalidOperationException("The KineL prefab is missing a controller, audio manager, or UI shape.");

                BuildTransport(player, audio, shape.GetType());
                BuildMusic(player, audio, shape.GetType());
                EditorSceneManager.MarkSceneDirty(scene);
                saved = EditorSceneManager.SaveScene(scene);
                if (!saved) throw new InvalidOperationException("Could not save the generated scene.");
            }
            finally
            {
                if (old.IsValid() && old.isLoaded) SceneManager.SetActiveScene(old);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (!saved) AssetDatabase.DeleteAsset(path); // Only this newly created, unique asset.
            }
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            Debug.Log("[C109] Created sketch player scene: " + path);
        }

        private static void BuildTransport(KinelPlayerController player, KinelAudioManager audio, Type shapeType)
        {
            var panel = MakeCanvas("Separated controls", 720, 204, new Vector3(-.05f, 1.06f, 2.35f), shapeType);
            Rounded("Transport panel", panel, 0, 25, 720, 148, Panel);
            var elapsed = Label("Elapsed", panel, -301, 55, 95, 36, "0:00", 27);
            var duration = Label("Duration", panel, 301, 55, 95, 36, "0:00", 27);
            var seek = Rail(panel, "Seek", 0, 55, 430);
            Label("Volume label", panel, -306, -8, 64, 36, "VOL", 18, Muted);
            var volume = Rail(panel, "Volume", -222, -8, 96);
            var back = Key(panel, "Back ten seconds", -87, -9, 76, 50, "-10s", out _);
            var toggle = Key(panel, "Play or pause", 0, -9, 76, 50, "Play", out var toggleText);
            var forward = Key(panel, "Forward ten seconds", 87, -9, 76, 50, "+10s", out _);
            var load = Key(panel, "Load URL", 280, -9, 112, 50, "Load", out _);
            var input = UrlField(panel, 0, -77, 680, 44);
            var controls = panel.gameObject.AddUdonSharpComponent<C109SketchControls>();
            Configure(controls, player, audio, seek, elapsed, duration, toggle, toggleText);
            var data = new SerializedObject(controls);
            Assign(data, "urlInput", input);
            Assign(data, "volumeSlider", volume);
            Assign(data, "loadButton", load);
            Assign(data, "backButton", back);
            Assign(data, "forwardButton", forward);
            data.ApplyModifiedPropertiesWithoutUndo();
            UdonSharpEditorUtility.CopyProxyToUdon(controls);
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(controls);
            Bind(load.onClick, udon, nameof(C109SketchControls.SubmitUrl));
            Bind(back.onClick, udon, nameof(C109SketchControls.SkipBack));
            Bind(forward.onClick, udon, nameof(C109SketchControls.SkipForward));
            Bind(volume.onValueChanged, udon, nameof(C109SketchControls.ChangeVolume));
        }

        private static void BuildMusic(KinelPlayerController player, KinelAudioManager audio, Type shapeType)
        {
            var panel = MakeCanvas("Music player", 286, 372, new Vector3(1.30f, 1.48f, 2.35f), shapeType);
            Rounded("Music panel", panel, 0, 0, 286, 372, Panel);
            var waves = Rect("Playback waves", panel, 0, 61, 240, 96);
            Label("Left wave", waves, -93, 0, 52, 66, "((", 41, Accent);
            Label("Right wave", waves, 93, 0, 52, 66, "))", 41, Accent);
            var disc = Disc("Record", panel, 0, 61, 137, Control);
            Disc("Groove", disc.rectTransform, 0, 0, 110, Accent);
            Disc("Label", disc.rectTransform, 0, 0, 104, Panel);
            var toggle = disc.gameObject.AddComponent<Button>();
            toggle.targetGraphic = disc;
            disc.raycastTarget = true;
            var toggleText = Label("Playback state", disc.rectTransform, 0, 0, 93, 44, "Play", 23);
            var title = Label("Track title", panel, 0, -49, 250, 51, "Untitled", 25);
            title.enableAutoSizing = true;
            title.fontSizeMin = 15;
            title.fontSizeMax = 25;
            var seek = Rail(panel, "Track seek", 0, -102, 238);
            var elapsed = Label("Elapsed", panel, -82, -144, 85, 32, "0:00", 21, Muted);
            var duration = Label("Duration", panel, 82, -144, 85, 32, "0:00", 21, Muted);
            var controls = panel.gameObject.AddUdonSharpComponent<C109SketchControls>();
            Configure(controls, player, audio, seek, elapsed, duration, toggle, toggleText);
            var data = new SerializedObject(controls);
            Assign(data, "titleText", title);
            Assign(data, "waveMark", waves.gameObject);
            data.ApplyModifiedPropertiesWithoutUndo();
            UdonSharpEditorUtility.CopyProxyToUdon(controls);
        }

        private static void Configure(C109SketchControls controls, KinelPlayerController player,
            KinelAudioManager audio, Slider seek, TMP_Text elapsed, TMP_Text duration, Button toggle, TMP_Text toggleText)
        {
            var data = new SerializedObject(controls);
            Assign(data, "player", player);
            Assign(data, "audioManager", audio);
            Assign(data, "seekSlider", seek);
            Assign(data, "elapsedText", elapsed);
            Assign(data, "durationText", duration);
            Assign(data, "toggleButton", toggle);
            Assign(data, "toggleText", toggleText);
            data.ApplyModifiedPropertiesWithoutUndo();
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(controls);
            Bind(toggle.onClick, udon, nameof(C109SketchControls.TogglePlayback));
            Bind(seek.onValueChanged, udon, nameof(C109SketchControls.ChangeSeek));
            var trigger = seek.gameObject.AddComponent<EventTrigger>();
            AddDrag(trigger, EventTriggerType.BeginDrag, udon, nameof(C109SketchControls.BeginSeekDrag));
            AddDrag(trigger, EventTriggerType.EndDrag, udon, nameof(C109SketchControls.EndSeekDrag));
        }

        private static void Assign(SerializedObject data, string name, UnityEngine.Object value)
        {
            var field = data.FindProperty(name);
            if (field == null) throw new InvalidOperationException("Missing serialized control field: " + name);
            field.objectReferenceValue = value;
        }

        private static void Bind(UnityEventBase callback, UdonBehaviour behaviour, string eventName)
        {
            UnityEventTools.AddStringPersistentListener(callback, behaviour.SendCustomEvent, eventName);
        }

        private static void AddDrag(EventTrigger trigger, EventTriggerType type, UdonBehaviour udon, string method)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            Bind(entry.callback, udon, method);
            trigger.triggers.Add(entry);
        }

        private static RectTransform MakeCanvas(string name, int width, int height, Vector3 pos, Type shape)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var root = (RectTransform)go.transform;
            root.position = pos;
            root.localScale = Vector3.one * .0023f;
            root.sizeDelta = new Vector2(width, height);
            go.AddComponent(shape);
            return root;
        }

        private static RectTransform Rect(string name, RectTransform parent, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private static Image Rounded(string name, RectTransform parent, float x, float y, float w, float h, Color color)
        {
            var image = Rect(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Image Disc(string name, RectTransform parent, float x, float y, float size, Color color)
        {
            var image = Rect(name, parent, x, y, size, size).gameObject.AddComponent<Image>();
            image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI Label(string name, RectTransform parent, float x, float y, float w, float h,
            string value, int size, Color? color = null)
        {
            var text = Rect(name, parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = TMP_Settings.defaultFontAsset;
            text.text = value;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Truncate;
            text.color = color ?? Ink;
            text.raycastTarget = false;
            return text;
        }

        private static Button Key(RectTransform parent, string name, int x, int y, int w, int h,
            string caption, out TMP_Text label)
        {
            var face = Rounded(name, parent, x, y, w, h, Control);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            label = Label("Label", face.rectTransform, 0, 0, w - 4, h - 4, caption, 23);
            return button;
        }

        private static VRCUrlInputField UrlField(RectTransform parent, int x, int y, int w, int h)
        {
            var face = Rounded("URL input", parent, x, y, w, h, Panel);
            face.raycastTarget = true;
            var input = face.gameObject.AddComponent<VRCUrlInputField>();
            input.targetGraphic = face;
            input.textComponent = UrlLabel("URL text", face.rectTransform, w - 32, h - 6, "", Ink);
            input.placeholder = UrlLabel("Placeholder", face.rectTransform, w - 32, h - 6, "Media URL", Muted);
            return input;
        }

        private static Text UrlLabel(string name, RectTransform parent, int width, int height, string value, Color color)
        {
            var text = Rect(name, parent, 0, 0, width, height).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = 23;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private static Slider Rail(RectTransform parent, string name, int x, int y, int width)
        {
            var hit = Rect(name, parent, x, y, width, 42);
            hit.gameObject.AddComponent<Image>().color = Color.clear;
            Rounded("Track", hit, 0, 0, width - 12, 7, Control);
            var fillArea = Rect("Fill area", hit, 0, 0, width - 12, 7);
            var fill = Rounded("Filled", fillArea, 0, 0, 0, 0, Accent);
            var handleArea = Rect("Handle area", hit, 0, 0, width - 12, 26);
            var handle = Disc("Thumb", handleArea, 0, 0, 22, Ink);
            handle.rectTransform.sizeDelta = new Vector2(22, -4);
            var slider = hit.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            return slider;
        }
    }
}
