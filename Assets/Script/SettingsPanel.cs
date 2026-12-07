using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

/// <summary>
/// The settings on the right of the screen (H): the direction of each rod, the
/// shape of the figures' feet, and every number and on/off setting of the augments. The list is made from the
/// assets, so a new augment or a new setting appears by itself.
///
/// In the editor a change goes into the asset, and stays. A build keeps its
/// changes on that computer. A new build starts from the project's values again.
/// </summary>
[DefaultExecutionOrder(-400)]
public class SettingsPanel : MonoBehaviour
{
    /// <summary>While it is open, the mouse works the panel and not a rod.</summary>
    public static bool IsOpen { get; private set; }

    public PanelSettings panelSettings;
    [Tooltip("The feet shape choice shown in the panel.")]
    public FootShapes footShapes;

    class Setting
    {
        public string key, label;
        public Type type;               // float, int, bool (0 or 1) or an enum (its index)
        public float low, high, original;
        public Func<float> get;
        public Action<float> set;
        public Object asset;
    }

    AugmentManager augments;
    readonly List<(AugmentDefinition augment, List<Setting> settings)> augmentSettings = new List<(AugmentDefinition, List<Setting>)>();
    readonly List<Setting> rodSettings = new List<Setting>();
    readonly List<Setting> footSettings = new List<Setting>();
    UIDocument document;

    // ---------------- SETTINGS ----------------

    void Awake()
    {
        IsOpen = false;

        SerialManager serial = FindAnyObjectByType<SerialManager>();
        if (serial != null && serial.profile != null)
        {
            foreach (RodHardwareProfile.Board b in serial.profile.boards)
            {
                Add(rodSettings, serial.profile, b.name + " slide", $"{b.name}: reverse slide", typeof(bool), null,
                    () => b.invertSlide ? 1f : 0f, v => b.invertSlide = v > 0.5f);
                Add(rodSettings, serial.profile, b.name + " rotation", $"{b.name}: reverse rotation", typeof(bool), null,
                    () => b.invertRotation ? 1f : 0f, v => b.invertRotation = v > 0.5f);
            }
        }

        if (footShapes != null)
            Add(footSettings, footShapes, "shape", "Shape", typeof(FootShapes.Shape), null,
                () => (float)footShapes.shape, v => { footShapes.shape = (FootShapes.Shape)Mathf.RoundToInt(v); FootShape.ApplyAll(); });

        augments = FindAnyObjectByType<AugmentManager>();
        if (augments == null) return;
        foreach (AugmentDefinition augment in augments.pool)
        {
            if (augment == null) continue;
            var settings = new List<Setting>();
            foreach (FieldInfo f in augment.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.Name == nameof(AugmentDefinition.allowBothTeams) && augment.scope == AugmentScope.Table) continue; // no effect there
                string label = Label(f.Name);
                if (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool))
                {
                    Add(settings, augment, f.Name, label, f.FieldType, f,
                        () => Convert.ToSingle(f.GetValue(augment)),
                        v => f.SetValue(augment, Convert.ChangeType(v, f.FieldType)));
                }
                else if (f.FieldType == typeof(Vector2)) // a range
                {
                    Add(settings, augment, f.Name + ".x", label + " (lowest)", typeof(float), f,
                        () => ((Vector2)f.GetValue(augment)).x,
                        v => f.SetValue(augment, new Vector2(v, ((Vector2)f.GetValue(augment)).y)));
                    Add(settings, augment, f.Name + ".y", label + " (highest)", typeof(float), f,
                        () => ((Vector2)f.GetValue(augment)).y,
                        v => f.SetValue(augment, new Vector2(((Vector2)f.GetValue(augment)).x, v)));
                }
            }
            augmentSettings.Add((augment, settings));
        }
    }

    void Add(List<Setting> list, Object asset, string name, string label, Type type, FieldInfo field, Func<float> get, Action<float> set)
    {
        var s = new Setting
        {
            key = $"{Application.buildGUID}/{asset.name}/{name}",
            label = label, type = type, asset = asset, get = get, set = set, original = get(),
        };

        // The slider's ends: the field's own limits, else up to three times its value.
        s.low = Mathf.Min(0f, 3f * s.original);
        s.high = Mathf.Max(type == typeof(int) ? 3f : s.original == 0f ? 1f : 0f, 3f * s.original);
        if (field?.GetCustomAttribute<MinAttribute>() is MinAttribute min) s.low = min.min;
        if (field?.GetCustomAttribute<RangeAttribute>() is RangeAttribute range) (s.low, s.high) = (range.min, range.max);

        if (!Application.isEditor && PlayerPrefs.HasKey(s.key)) set(PlayerPrefs.GetFloat(s.key));
        list.Add(s);
    }

    static void Change(Setting s, float value)
    {
        s.set(value);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(s.asset);
#else
        PlayerPrefs.SetFloat(s.key, value);
#endif
    }

    // "hiddenOpacity" → "Hidden opacity"
    static string Label(string field)
    {
        string words = Regex.Replace(field, "([a-z])([A-Z])", m => m.Groups[1].Value + " " + m.Groups[2].Value.ToLowerInvariant());
        return char.ToUpperInvariant(words[0]) + words.Substring(1);
    }

    // ---------------- PANEL ----------------

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame) Show(!IsOpen);
    }

    void OnDestroy() => IsOpen = false;

    void Show(bool open)
    {
        IsOpen = open;
        if (RodInputHub.Instance != null) RodInputHub.Instance.showHud = open; // the info on the left

        if (document == null) Build();
        document.rootVisualElement.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        if (!open) PlayerPrefs.Save();
    }

    void Build()
    {
        document = gameObject.AddComponent<UIDocument>();
        document.panelSettings = panelSettings;

        var panel = new ScrollView { mouseWheelScrollSize = 400f };
        panel.style.position = Position.Absolute;
        panel.style.top = panel.style.right = panel.style.bottom = 0;
        panel.style.width = 520;
        panel.style.paddingLeft = panel.style.paddingRight = panel.style.paddingTop = 14;
        panel.style.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 0.92f);
        document.rootVisualElement.Add(panel);

        var rods = AddSection(panel, "Rods", rodSettings, "Recalibrate (put every rod in the middle first)",
            () => { if (SerialManager.Instance != null) SerialManager.Instance.Recalibrate(); });
        rods.value = true;
        if (footSettings.Count > 0) AddSection(panel, "Feet", footSettings, null, null);

        foreach ((AugmentDefinition augment, List<Setting> settings) in augmentSettings)
            AddSection(panel, augment.Name, settings, "Try now", () => augments.Try(augment));
    }

    static Foldout AddSection(VisualElement panel, string title, List<Setting> settings, string action, Action onAction)
    {
        var section = new Foldout { text = title, value = false };
        section.style.color = Color.white;
        section.style.fontSize = 17;
        section.style.marginBottom = 6;
        panel.Add(section);
        Fill(section, settings, action, onAction);
        return section;
    }

    static void Fill(Foldout section, List<Setting> settings, string action, Action onAction)
    {
        section.Clear();
        foreach (Setting s in settings) section.Add(Control(s));

        if (onAction != null) section.Add(new Button(onAction) { text = action });
        section.Add(new Button(() =>
        {
            foreach (Setting s in settings) Change(s, s.original);
            Fill(section, settings, action, onAction);
        }) { text = "Reset" });

        // No keyboard focus: else Enter and Space would also press the last button.
        section.Query().ForEach(e => e.focusable = false);
    }

    static VisualElement Control(Setting s)
    {
        if (s.type == typeof(bool))
        {
            var toggle = new Toggle(s.label) { value = s.get() > 0.5f };
            toggle.RegisterValueChangedCallback(e => Change(s, e.newValue ? 1f : 0f));
            return Styled(toggle);
        }
        if (s.type.IsEnum)
        {
            var choice = new RadioButtonGroup(s.label, new List<string>(Enum.GetNames(s.type))) { value = Mathf.RoundToInt(s.get()) };
            choice.RegisterValueChangedCallback(e => Change(s, e.newValue));
            return Styled(choice);
        }
        if (s.type == typeof(int))
        {
            var slider = new SliderInt(s.label, (int)s.low, (int)s.high) { showInputField = true, value = (int)s.get() };
            slider.RegisterValueChangedCallback(e => Change(s, e.newValue));
            return Styled(slider);
        }
        else
        {
            var slider = new Slider(s.label, s.low, s.high) { showInputField = true, value = s.get() };
            int decimals = s.high - s.low > 20f ? 1 : s.high - s.low > 2f ? 2 : 3;
            slider.RegisterValueChangedCallback(e =>
            {
                float rounded = (float)Math.Round(e.newValue, decimals);
                slider.SetValueWithoutNotify(rounded);
                Change(s, rounded);
            });
            return Styled(slider);
        }
    }

    static VisualElement Styled<T>(BaseField<T> field)
    {
        field.Query<Label>().ForEach(l => l.style.color = Color.white); // also the choices of a RadioButtonGroup
        field.labelElement.style.width = 210;
        field.style.fontSize = 15;
        return field;
    }
}
