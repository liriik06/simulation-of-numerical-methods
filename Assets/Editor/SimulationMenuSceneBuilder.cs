using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

public static class SimulationMenuSceneBuilder
{
    private const string MenuScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PendulumScenePath = "Assets/Scenes/PendulumOnANonElasticRopeScene.unity";
    private const string FontAssetPath = "Assets/UI/Fonts/LiberationSans Cyrillic SDF.asset";

    // Experimental scenes used by the current research plan.
    // Rebuild Start Menu adds these to Build Settings when the assets exist.
    private static readonly string[] ExperimentScenePaths =
    {
        "Assets/Scenes/FallingObject.unity",
        "Assets/Scenes/BallisticMovement.unity",
        PendulumScenePath,
        "Assets/Scenes/CollisionOfPendulums.unity",
        "Assets/Scenes/ChainOfPendulums.unity"
    };

    private static readonly Color BackgroundColor = new Color32(12, 20, 35, 255);
    private static readonly Color PanelColor = new Color32(24, 36, 57, 248);
    private static readonly Color FieldColor = new Color32(37, 53, 79, 255);
    private static readonly Color FieldHighlightColor = new Color32(51, 72, 105, 255);
    private static readonly Color AccentColor = new Color32(53, 154, 255, 255);
    private static readonly Color AccentHighlightColor = new Color32(87, 177, 255, 255);
    private static readonly Color SecondaryButtonColor = new Color32(45, 67, 96, 255);
    private static readonly Color TextColor = new Color32(239, 245, 255, 255);
    private static readonly Color MutedTextColor = new Color32(166, 183, 207, 255);

    [MenuItem("Tools/Numerical Methods/Rebuild Start Menu")]
    public static void BuildStartMenu()
    {
        Scene scene = EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
        GameObject previousRoot = GameObject.Find("SimulationMenuRoot");
        if (previousRoot != null)
        {
            Object.DestroyImmediate(previousRoot);
        }

        TMP_FontAsset font = GetOrCreateCyrillicFont();
        GameObject root = CreateUiObject(
            "SimulationMenuRoot",
            null,
            typeof(Canvas),
            typeof(UnityEngine.UI.CanvasScaler),
            typeof(UnityEngine.UI.GraphicRaycaster),
            typeof(SimulationMenuController));

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;

        UnityEngine.UI.CanvasScaler scaler = root.GetComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform rootRect = root.GetComponent<RectTransform>();
        Stretch(rootRect);

        GameObject background = CreateUiObject(
            "Background",
            root.transform,
            typeof(UnityEngine.UI.Image));
        Stretch(background.GetComponent<RectTransform>());
        UnityEngine.UI.Image backgroundImage = background.GetComponent<UnityEngine.UI.Image>();
        backgroundImage.color = BackgroundColor;
        backgroundImage.raycastTarget = false;

        GameObject panel = CreateUiObject(
            "MenuPanel",
            root.transform,
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.VerticalLayoutGroup));
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        // A little taller than the previous panel to fit the time-step controls.
        panelRect.sizeDelta = new Vector2(880f, 1000f);

        UnityEngine.UI.Image panelImage = panel.GetComponent<UnityEngine.UI.Image>();
        panelImage.color = PanelColor;
        panelImage.raycastTarget = false;

        UnityEngine.UI.VerticalLayoutGroup layout = panel.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
        layout.padding = new RectOffset(48, 48, 34, 34);
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        CreateText(panel.transform, "Title", "Лаборатория численных методов", font, 38f, FontStyles.Bold, TextColor, 58f);
        CreateText(
            panel.transform,
            "Subtitle",
            "Настройте эксперимент, выберите сцену и сохраните результаты в CSV.",
            font,
            20f,
            FontStyles.Normal,
            MutedTextColor,
            34f);

        CreateSectionLabel(panel.transform, "MethodLabel", "Численный метод", font);
        TMP_Dropdown methodDropdown = CreateDropdown(panel.transform, "MethodDropdown", font);

        CreateSectionLabel(panel.transform, "SceneLabel", "Сцена симуляции", font);
        TMP_Dropdown sceneDropdown = CreateDropdown(panel.transform, "SceneDropdown", font);

        CreateSectionLabel(panel.transform, "DurationLabel", "Длительность симуляции", font);
        TMP_Text durationValue = CreateText(
            panel.transform,
            "DurationValue",
            "00:10 (10 с)",
            font,
            23f,
            FontStyles.Bold,
            TextColor,
            30f);
        UnityEngine.UI.Slider durationSlider = CreateSlider(panel.transform, "DurationSlider");
        CreateText(
            panel.transform,
            "DurationRangeHint",
            "От 5 секунд до 1 часа · время считается по шагам симуляции",
            font,
            17f,
            FontStyles.Normal,
            MutedTextColor,
            22f);

        // Fixed time-step selection: one ToggleGroup with three mutually exclusive options.
        CreateSectionLabel(panel.transform, "FixedTimeStepLabel", "Длительность физического шага", font);
        UnityEngine.UI.ToggleGroup fixedTimeStepToggleGroup =
            CreateFixedTimeStepToggleGroup(panel.transform, "FixedTimeStepToggleGroup");
        UnityEngine.UI.Toggle fixedStep002Toggle = CreateFixedTimeStepToggle(
            fixedTimeStepToggleGroup.transform,
            "FixedStep002Toggle",
            "0,02 с",
            font);
        UnityEngine.UI.Toggle fixedStep001Toggle = CreateFixedTimeStepToggle(
            fixedTimeStepToggleGroup.transform,
            "FixedStep001Toggle",
            "0,01 с",
            font);
        UnityEngine.UI.Toggle fixedStep0005Toggle = CreateFixedTimeStepToggle(
            fixedTimeStepToggleGroup.transform,
            "FixedStep0005Toggle",
            "0,005 с",
            font);

        fixedStep002Toggle.group = fixedTimeStepToggleGroup;
        fixedStep001Toggle.group = fixedTimeStepToggleGroup;
        fixedStep0005Toggle.group = fixedTimeStepToggleGroup;
        fixedTimeStepToggleGroup.allowSwitchOff = false;
        fixedStep002Toggle.SetIsOnWithoutNotify(true);

        CreateSectionLabel(panel.transform, "OutputLabel", "Папка сохранения CSV", font);
        TMP_Text outputDirectory = CreateText(
            panel.transform,
            "OutputDirectory",
            "Папка не выбрана",
            font,
            17f,
            FontStyles.Normal,
            MutedTextColor,
            48f);
        outputDirectory.alignment = TextAlignmentOptions.MidlineLeft;
        outputDirectory.overflowMode = TextOverflowModes.Ellipsis;

        UnityEngine.UI.Button chooseFolderButton = CreateButton(
            panel.transform,
            "ChooseOutputDirectoryButton",
            "Выбрать папку для CSV…",
            font,
            SecondaryButtonColor,
            FieldHighlightColor,
            52f);

        UnityEngine.UI.Button startButton = CreateButton(
            panel.transform,
            "StartSimulationButton",
            "Запустить симуляцию",
            font,
            AccentColor,
            AccentHighlightColor,
            58f);

        UnityEngine.UI.Button plotterButton = CreateButton(
            panel.transform,
            "OpenPlotterButton",
            "Построить график из CSV",
            font,
            SecondaryButtonColor,
            FieldHighlightColor,
            52f);

        TMP_Text status = CreateText(
            panel.transform,
            "Status",
            "Выберите параметры и запустите эксперимент.",
            font,
            17f,
            FontStyles.Normal,
            MutedTextColor,
            42f);

        SimulationMenuController controller = root.GetComponent<SimulationMenuController>();
        SerializedObject serializedController = new SerializedObject(controller);
        Assign(serializedController, "methodDropdown", methodDropdown);
        Assign(serializedController, "sceneDropdown", sceneDropdown);
        Assign(serializedController, "durationSlider", durationSlider);
        Assign(serializedController, "durationValueText", durationValue);
        Assign(serializedController, "outputDirectoryText", outputDirectory);
        Assign(serializedController, "statusText", status);
        Assign(serializedController, "startButton", startButton);
        Assign(serializedController, "chooseOutputDirectoryButton", chooseFolderButton);
        Assign(serializedController, "openPlotterButton", plotterButton);
        Assign(serializedController, "fixedTimeStepToggleGroup", fixedTimeStepToggleGroup);
        Assign(serializedController, "fixedStep002Toggle", fixedStep002Toggle);
        Assign(serializedController, "fixedStep001Toggle", fixedStep001Toggle);
        Assign(serializedController, "fixedStep0005Toggle", fixedStep0005Toggle);
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        EnsureEventSystem();
        EnsureBuildSettings();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        Debug.Log("Simulation start menu rebuilt in SampleScene; time-step toggles assigned and experiment scenes checked in Build Settings.");
    }

    private static TMP_FontAsset GetOrCreateCyrillicFont()
    {
        TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (existing != null)
        {
            return existing;
        }

        EnsureAssetFolder("Assets/UI");
        EnsureAssetFolder("Assets/UI/Fonts");

        Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(
            "Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        if (sourceFont == null)
        {
            throw new System.InvalidOperationException(
                "Не найден исходный шрифт Assets/TextMesh Pro/Fonts/LiberationSans.ttf.");
        }

        TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
            sourceFont,
            90,
            9,
            GlyphRenderMode.SDFAA,
            1024,
            1024,
            AtlasPopulationMode.Dynamic,
            true);

        if (fontAsset == null)
        {
            throw new System.InvalidOperationException("Не удалось создать динамический TMP-шрифт.");
        }

        fontAsset.name = "LiberationSans Cyrillic SDF";
        fontAsset.material.name = "LiberationSans Cyrillic SDF Material";
        fontAsset.atlasTextures[0].name = "LiberationSans Cyrillic SDF Atlas";
        AssetDatabase.CreateAsset(fontAsset, FontAssetPath);
        AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        return fontAsset;
    }

    private static void EnsureAssetFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, name);
    }

    private static GameObject CreateUiObject(
        string name,
        Transform parent,
        params System.Type[] components)
    {
        List<System.Type> types = new List<System.Type> { typeof(RectTransform) };
        types.AddRange(components);
        GameObject gameObject = new GameObject(name, types.ToArray());
        gameObject.layer = LayerMask.NameToLayer("UI");
        if (parent != null)
        {
            gameObject.transform.SetParent(parent, false);
        }
        return gameObject;
    }

    private static TMP_Text CreateSectionLabel(
        Transform parent,
        string name,
        string value,
        TMP_FontAsset font)
    {
        TMP_Text label = CreateText(parent, name, value, font, 19f, FontStyles.Bold, TextColor, 26f);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }

    private static TMP_Text CreateText(
        Transform parent,
        string name,
        string value,
        TMP_FontAsset font,
        float fontSize,
        FontStyles style,
        Color color,
        float height)
    {
        GameObject textObject = CreateUiObject(
            name,
            parent,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI),
            typeof(UnityEngine.UI.LayoutElement));
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;

        UnityEngine.UI.LayoutElement element = textObject.GetComponent<UnityEngine.UI.LayoutElement>();
        element.preferredHeight = height;
        element.minHeight = height;
        return text;
    }

    private static UnityEngine.UI.ToggleGroup CreateFixedTimeStepToggleGroup(
        Transform parent,
        string name)
    {
        GameObject groupObject = CreateUiObject(
            name,
            parent,
            typeof(UnityEngine.UI.ToggleGroup),
            typeof(UnityEngine.UI.HorizontalLayoutGroup),
            typeof(UnityEngine.UI.LayoutElement));

        UnityEngine.UI.LayoutElement element = groupObject.GetComponent<UnityEngine.UI.LayoutElement>();
        element.preferredHeight = 50f;
        element.minHeight = 50f;

        UnityEngine.UI.HorizontalLayoutGroup layout =
            groupObject.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        layout.padding = new RectOffset(0, 0, 0, 0);
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        UnityEngine.UI.ToggleGroup toggleGroup = groupObject.GetComponent<UnityEngine.UI.ToggleGroup>();
        toggleGroup.allowSwitchOff = false;
        return toggleGroup;
    }

    private static UnityEngine.UI.Toggle CreateFixedTimeStepToggle(
        Transform parent,
        string name,
        string label,
        TMP_FontAsset font)
    {
        GameObject toggleObject = CreateUiObject(
            name,
            parent,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.Toggle),
            typeof(UnityEngine.UI.LayoutElement));

        UnityEngine.UI.Image background = toggleObject.GetComponent<UnityEngine.UI.Image>();
        background.color = FieldColor;

        UnityEngine.UI.LayoutElement layout = toggleObject.GetComponent<UnityEngine.UI.LayoutElement>();
        layout.minHeight = 50f;
        layout.preferredHeight = 50f;
        layout.flexibleWidth = 1f;

        UnityEngine.UI.Toggle toggle = toggleObject.GetComponent<UnityEngine.UI.Toggle>();
        toggle.targetGraphic = background;
        toggle.transition = UnityEngine.UI.Selectable.Transition.ColorTint;

        UnityEngine.UI.ColorBlock colors = toggle.colors;
        colors.normalColor = FieldColor;
        colors.highlightedColor = FieldHighlightColor;
        colors.pressedColor = Color.Lerp(FieldColor, Color.black, 0.2f);
        colors.selectedColor = FieldHighlightColor;
        colors.disabledColor = new Color(FieldColor.r, FieldColor.g, FieldColor.b, 0.4f);
        colors.colorMultiplier = 1f;
        toggle.colors = colors;

        // Checkbox square.
        GameObject checkBackgroundObject = CreateUiObject(
            "Check Background",
            toggleObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image));
        RectTransform checkBackgroundRect = checkBackgroundObject.GetComponent<RectTransform>();
        checkBackgroundRect.anchorMin = checkBackgroundRect.anchorMax = new Vector2(0f, 0.5f);
        checkBackgroundRect.pivot = new Vector2(0f, 0.5f);
        checkBackgroundRect.anchoredPosition = new Vector2(12f, 0f);
        checkBackgroundRect.sizeDelta = new Vector2(22f, 22f);

        UnityEngine.UI.Image checkBackground = checkBackgroundObject.GetComponent<UnityEngine.UI.Image>();
        checkBackground.color = SecondaryButtonColor;
        checkBackground.raycastTarget = false;

        GameObject checkmarkObject = CreateUiObject(
            "Checkmark",
            checkBackgroundObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        Stretch(checkmarkObject.GetComponent<RectTransform>(), 1f, 1f, 1f, 1f);

        TextMeshProUGUI checkmark = checkmarkObject.GetComponent<TextMeshProUGUI>();
        checkmark.font = font;
        checkmark.text = "✓";
        checkmark.fontSize = 19f;
        checkmark.fontStyle = FontStyles.Bold;
        checkmark.color = AccentHighlightColor;
        checkmark.alignment = TextAlignmentOptions.Center;
        checkmark.raycastTarget = false;
        toggle.graphic = checkmark;

        // Label next to the checkbox.
        GameObject labelObject = CreateUiObject(
            "Label",
            toggleObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(48f, 2f);
        labelRect.offsetMax = new Vector2(-6f, -2f);

        TextMeshProUGUI labelText = labelObject.GetComponent<TextMeshProUGUI>();
        labelText.font = font;
        labelText.text = label;
        labelText.fontSize = 18f;
        labelText.fontStyle = FontStyles.Bold;
        labelText.color = TextColor;
        labelText.alignment = TextAlignmentOptions.MidlineLeft;
        labelText.textWrappingMode = TextWrappingModes.NoWrap;
        labelText.raycastTarget = false;

        return toggle;
    }

    private static UnityEngine.UI.Button CreateButton(
        Transform parent,
        string name,
        string label,
        TMP_FontAsset font,
        Color normalColor,
        Color highlightedColor,
        float height)
    {
        GameObject buttonObject = CreateUiObject(
            name,
            parent,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.Button),
            typeof(UnityEngine.UI.LayoutElement));
        UnityEngine.UI.Image image = buttonObject.GetComponent<UnityEngine.UI.Image>();
        image.color = normalColor;

        UnityEngine.UI.Button button = buttonObject.GetComponent<UnityEngine.UI.Button>();
        button.targetGraphic = image;
        UnityEngine.UI.ColorBlock colors = button.colors;
        colors.normalColor = normalColor;
        colors.highlightedColor = highlightedColor;
        colors.pressedColor = Color.Lerp(normalColor, Color.black, 0.2f);
        colors.selectedColor = highlightedColor;
        colors.disabledColor = new Color(normalColor.r, normalColor.g, normalColor.b, 0.4f);
        colors.colorMultiplier = 1f;
        button.colors = colors;

        UnityEngine.UI.LayoutElement element = buttonObject.GetComponent<UnityEngine.UI.LayoutElement>();
        element.preferredHeight = height;
        element.minHeight = height;

        GameObject labelObject = CreateUiObject(
            "Label",
            buttonObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        Stretch(labelObject.GetComponent<RectTransform>(), 16f, 16f, 4f, 4f);
        TextMeshProUGUI labelText = labelObject.GetComponent<TextMeshProUGUI>();
        labelText.font = font;
        labelText.text = label;
        labelText.fontSize = 20f;
        labelText.fontStyle = FontStyles.Bold;
        labelText.color = TextColor;
        labelText.alignment = TextAlignmentOptions.Center;
        labelText.raycastTarget = false;
        return button;
    }

    private static TMP_Dropdown CreateDropdown(Transform parent, string name, TMP_FontAsset font)
    {
        GameObject dropdownObject = CreateUiObject(
            name,
            parent,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(TMP_Dropdown),
            typeof(UnityEngine.UI.LayoutElement));
        UnityEngine.UI.Image image = dropdownObject.GetComponent<UnityEngine.UI.Image>();
        image.color = FieldColor;

        UnityEngine.UI.LayoutElement layoutElement = dropdownObject.GetComponent<UnityEngine.UI.LayoutElement>();
        layoutElement.preferredHeight = 52f;
        layoutElement.minHeight = 52f;

        GameObject captionObject = CreateUiObject(
            "Label",
            dropdownObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        Stretch(captionObject.GetComponent<RectTransform>(), 18f, 52f, 4f, 4f);
        TextMeshProUGUI caption = captionObject.GetComponent<TextMeshProUGUI>();
        caption.font = font;
        caption.fontSize = 19f;
        caption.color = TextColor;
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        caption.raycastTarget = false;

        GameObject arrowObject = CreateUiObject(
            "Arrow",
            dropdownObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        RectTransform arrowRect = arrowObject.GetComponent<RectTransform>();
        arrowRect.anchorMin = arrowRect.anchorMax = new Vector2(1f, 0.5f);
        arrowRect.pivot = new Vector2(1f, 0.5f);
        arrowRect.anchoredPosition = new Vector2(-12f, 0f);
        arrowRect.sizeDelta = new Vector2(34f, 34f);
        TextMeshProUGUI arrow = arrowObject.GetComponent<TextMeshProUGUI>();
        arrow.font = font;
        arrow.text = "▼";
        arrow.fontSize = 17f;
        arrow.color = MutedTextColor;
        arrow.alignment = TextAlignmentOptions.Center;
        arrow.raycastTarget = false;

        GameObject templateObject = CreateUiObject(
            "Template",
            dropdownObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.ScrollRect));
        RectTransform templateRect = templateObject.GetComponent<RectTransform>();
        templateRect.anchorMin = new Vector2(0f, 0f);
        templateRect.anchorMax = new Vector2(1f, 0f);
        templateRect.pivot = new Vector2(0.5f, 1f);
        templateRect.anchoredPosition = new Vector2(0f, -4f);
        templateRect.sizeDelta = new Vector2(0f, 220f);
        templateObject.GetComponent<UnityEngine.UI.Image>().color = FieldColor;

        GameObject viewportObject = CreateUiObject(
            "Viewport",
            templateObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.RectMask2D));
        RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
        Stretch(viewportRect, 4f, 4f, 4f, 4f);
        UnityEngine.UI.Image viewportImage = viewportObject.GetComponent<UnityEngine.UI.Image>();
        viewportImage.color = FieldColor;
        viewportImage.raycastTarget = true;

        GameObject contentObject = CreateUiObject(
            "Content",
            viewportObject.transform,
            typeof(UnityEngine.UI.VerticalLayoutGroup),
            typeof(UnityEngine.UI.ContentSizeFitter));
        RectTransform contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;
        UnityEngine.UI.VerticalLayoutGroup contentLayout = contentObject.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
        contentLayout.spacing = 2f;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;
        contentObject.GetComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit =
            UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

        GameObject itemObject = CreateUiObject(
            "Item",
            contentObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image),
            typeof(UnityEngine.UI.Toggle),
            typeof(UnityEngine.UI.LayoutElement));
        UnityEngine.UI.Image itemImage = itemObject.GetComponent<UnityEngine.UI.Image>();
        itemImage.color = FieldColor;
        UnityEngine.UI.LayoutElement itemLayout = itemObject.GetComponent<UnityEngine.UI.LayoutElement>();
        itemLayout.preferredHeight = 44f;
        itemLayout.minHeight = 44f;

        GameObject itemLabelObject = CreateUiObject(
            "Item Label",
            itemObject.transform,
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        Stretch(itemLabelObject.GetComponent<RectTransform>(), 16f, 12f, 2f, 2f);
        TextMeshProUGUI itemLabel = itemLabelObject.GetComponent<TextMeshProUGUI>();
        itemLabel.font = font;
        itemLabel.fontSize = 18f;
        itemLabel.color = TextColor;
        itemLabel.alignment = TextAlignmentOptions.MidlineLeft;
        itemLabel.raycastTarget = false;

        UnityEngine.UI.Toggle toggle = itemObject.GetComponent<UnityEngine.UI.Toggle>();
        toggle.targetGraphic = itemImage;
        toggle.graphic = null;

        UnityEngine.UI.ScrollRect scrollRect = templateObject.GetComponent<UnityEngine.UI.ScrollRect>();
        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 24f;

        TMP_Dropdown dropdown = dropdownObject.GetComponent<TMP_Dropdown>();
        dropdown.targetGraphic = image;
        dropdown.template = templateRect;
        dropdown.captionText = caption;
        dropdown.itemText = itemLabel;

        // Не назначаем itemImage: пункты содержат только текст.
        dropdown.itemImage = null;

        dropdown.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        UnityEngine.UI.ColorBlock dropdownColors = dropdown.colors;
        dropdownColors.normalColor = FieldColor;
        dropdownColors.highlightedColor = FieldHighlightColor;
        dropdownColors.pressedColor = Color.Lerp(FieldColor, Color.black, 0.2f);
        dropdownColors.selectedColor = FieldHighlightColor;
        dropdown.colors = dropdownColors;

        templateObject.SetActive(false);
        return dropdown;
    }

    private static UnityEngine.UI.Slider CreateSlider(Transform parent, string name)
    {
        GameObject sliderObject = CreateUiObject(
            name,
            parent,
            typeof(UnityEngine.UI.Slider),
            typeof(UnityEngine.UI.LayoutElement));
        UnityEngine.UI.LayoutElement layout = sliderObject.GetComponent<UnityEngine.UI.LayoutElement>();
        layout.preferredHeight = 38f;
        layout.minHeight = 38f;

        GameObject backgroundObject = CreateUiObject(
            "Background",
            sliderObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image));
        RectTransform backgroundRect = backgroundObject.GetComponent<RectTransform>();
        backgroundRect.anchorMin = new Vector2(0f, 0.5f);
        backgroundRect.anchorMax = new Vector2(1f, 0.5f);
        backgroundRect.sizeDelta = new Vector2(-20f, 8f);
        backgroundRect.anchoredPosition = Vector2.zero;
        backgroundObject.GetComponent<UnityEngine.UI.Image>().color = new Color32(15, 25, 40, 255);

        GameObject fillAreaObject = CreateUiObject("Fill Area", sliderObject.transform);
        RectTransform fillAreaRect = fillAreaObject.GetComponent<RectTransform>();
        Stretch(fillAreaRect, 10f, 10f, 13f, 13f);
        GameObject fillObject = CreateUiObject(
            "Fill",
            fillAreaObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image));
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        Stretch(fillRect);
        fillObject.GetComponent<UnityEngine.UI.Image>().color = AccentColor;

        GameObject handleAreaObject = CreateUiObject("Handle Slide Area", sliderObject.transform);
        RectTransform handleAreaRect = handleAreaObject.GetComponent<RectTransform>();
        Stretch(handleAreaRect, 10f, 10f, 0f, 0f);
        GameObject handleObject = CreateUiObject(
            "Handle",
            handleAreaObject.transform,
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image));
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        handleRect.anchorMin = handleRect.anchorMax = new Vector2(0.5f, 0.5f);
        handleRect.pivot = new Vector2(0.5f, 0.5f);
        handleRect.anchoredPosition = Vector2.zero;
        handleRect.sizeDelta = new Vector2(24f, 24f);
        UnityEngine.UI.Image handleImage = handleObject.GetComponent<UnityEngine.UI.Image>();
        handleImage.color = TextColor;

        UnityEngine.UI.Slider slider = sliderObject.GetComponent<UnityEngine.UI.Slider>();
        slider.fillRect = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImage;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        return slider;
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null)
        {
            return;
        }

        GameObject eventSystemObject = new GameObject(
            "EventSystem",
            typeof(EventSystem),
            typeof(InputSystemUIInputModule));
        InputSystemUIInputModule inputModule = eventSystemObject.GetComponent<InputSystemUIInputModule>();
        inputModule.AssignDefaultActions();
    }

    private static void EnsureBuildSettings()
    {
        EditorBuildSettingsScene[] previousScenes = EditorBuildSettings.scenes;
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
        HashSet<string> addedPaths = new HashSet<string>();

        AddBuildScene(scenes, addedPaths, MenuScenePath, true);

        foreach (string scenePath in ExperimentScenePaths)
        {
            AddBuildScene(scenes, addedPaths, scenePath, true);
        }

        // Keep any other scenes that were already configured in Build Settings.
        foreach (EditorBuildSettingsScene existingScene in previousScenes)
        {
            if (existingScene == null || string.IsNullOrWhiteSpace(existingScene.path))
            {
                continue;
            }

            if (addedPaths.Add(existingScene.path))
            {
                scenes.Add(existingScene);
            }
        }

        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void AddBuildScene(
        List<EditorBuildSettingsScene> scenes,
        HashSet<string> addedPaths,
        string scenePath,
        bool enabled)
    {
        if (!addedPaths.Add(scenePath))
        {
            return;
        }

        SceneAsset sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
        if (sceneAsset == null)
        {
            addedPaths.Remove(scenePath);
            Debug.LogWarning($"SimulationMenuSceneBuilder: scene asset not found: {scenePath}");
            return;
        }

        scenes.Add(new EditorBuildSettingsScene(scenePath, enabled));
    }

    private static void Assign(SerializedObject serializedObject, string propertyName, Object value)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null)
        {
            Debug.LogError($"SimulationMenuSceneBuilder: serialized field '{propertyName}' was not found.");
            return;
        }

        property.objectReferenceValue = value;
    }

    private static void Stretch(
        RectTransform rect,
        float left = 0f,
        float right = 0f,
        float top = 0f,
        float bottom = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }
}
