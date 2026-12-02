using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed class SimulationMenuController : MonoBehaviour
{
    [Header("Controls")]
    [SerializeField] private TMP_Dropdown methodDropdown;
    [SerializeField] private TMP_Dropdown sceneDropdown;
    [SerializeField] private Slider durationSlider;
    [SerializeField] private TMP_Text durationValueText;
    [SerializeField] private TMP_Text outputDirectoryText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button startButton;
    [SerializeField] private Button chooseOutputDirectoryButton;
    [SerializeField] private Button openPlotterButton;

    [Header("Fixed Time Step")]
    [SerializeField] private ToggleGroup fixedTimeStepToggleGroup;
    [SerializeField] private Toggle fixedStep002Toggle;
    [SerializeField] private Toggle fixedStep001Toggle;
    [SerializeField] private Toggle fixedStep0005Toggle;

    private const float DefaultFixedTimeStep = 0.02f;
    private const string FixedTimeStepPreferenceKey = "Simulation.FixedTimeStep";

    private readonly List<string> simulationScenePaths = new List<string>();
    private string selectedOutputDirectory;
    private float selectedFixedTimeStep = DefaultFixedTimeStep;

    private static readonly string[] MethodDisplayNames =
    {
        "Явный Эйлер (Explicit Euler)",
        "Симплектический Эйлер (Symplectic Euler)",
        "Метод Верле (Velocity Verlet)",
        "Рунге — Кутта 4-го порядка (RK4)"
    };

    private void Awake()
    {
        PopulateMethodDropdown();
        PopulateSceneDropdown();
        InitializeFixedTimeStepToggles();

        durationSlider.minValue = 5f;
        durationSlider.maxValue = 3600f;
        durationSlider.wholeNumbers = true;
        durationSlider.SetValueWithoutNotify(SimulationSessionSettings.SavedDuration);

        selectedOutputDirectory = SimulationSessionSettings.SavedOutputDirectory;
        UpdateDurationLabel(durationSlider.value);
        UpdateOutputDirectoryLabel();
        SetStatus(simulationScenePaths.Count > 0
            ? "Выберите параметры и запустите эксперимент."
            : "В Build Settings нет доступных сцен симуляции.",
            simulationScenePaths.Count == 0);

        durationSlider.onValueChanged.AddListener(UpdateDurationLabel);
        chooseOutputDirectoryButton.onClick.AddListener(ChooseOutputDirectory);
        openPlotterButton.onClick.AddListener(OpenPlotter);
        startButton.onClick.AddListener(StartSimulation);
        startButton.interactable = simulationScenePaths.Count > 0;
    }

    private void OnDestroy()
    {
        if (durationSlider != null)
        {
            durationSlider.onValueChanged.RemoveListener(UpdateDurationLabel);
        }

        if (fixedStep002Toggle != null)
            fixedStep002Toggle.onValueChanged.RemoveListener(OnFixedStep002Changed);

        if (fixedStep001Toggle != null)
            fixedStep001Toggle.onValueChanged.RemoveListener(OnFixedStep001Changed);

        if (fixedStep0005Toggle != null)
            fixedStep0005Toggle.onValueChanged.RemoveListener(OnFixedStep0005Changed);

        chooseOutputDirectoryButton?.onClick.RemoveListener(ChooseOutputDirectory);
        openPlotterButton?.onClick.RemoveListener(OpenPlotter);
        startButton?.onClick.RemoveListener(StartSimulation);
    }

    private void PopulateMethodDropdown()
    {
        methodDropdown.ClearOptions();
        methodDropdown.AddOptions(new List<string>(MethodDisplayNames));
        methodDropdown.SetValueWithoutNotify((int)SimulationSessionSettings.SavedMethod);
        methodDropdown.RefreshShownValue();
    }

    private void PopulateSceneDropdown()
    {
        simulationScenePaths.Clear();
        sceneDropdown.ClearOptions();

        string currentScenePath = SceneManager.GetActiveScene().path;
        List<string> names = new List<string>();
        for (int index = 0; index < SceneManager.sceneCountInBuildSettings; index++)
        {
            string scenePath = SceneUtility.GetScenePathByBuildIndex(index);
            if (string.IsNullOrWhiteSpace(scenePath) || scenePath == currentScenePath)
            {
                continue;
            }

            simulationScenePaths.Add(scenePath);
            names.Add(GetSceneDisplayName(scenePath));
        }

        if (names.Count == 0)
        {
            names.Add("Нет доступных сцен");
        }

        sceneDropdown.AddOptions(names);
        sceneDropdown.SetValueWithoutNotify(0);
        sceneDropdown.RefreshShownValue();
        sceneDropdown.interactable = simulationScenePaths.Count > 0;
    }

    private void InitializeFixedTimeStepToggles()
    {
        if (fixedTimeStepToggleGroup == null ||
            fixedStep002Toggle == null ||
            fixedStep001Toggle == null ||
            fixedStep0005Toggle == null)
        {
            UnityEngine.Debug.LogError(
                "SimulationMenuController: назначьте ToggleGroup и все три переключателя временного шага в Inspector.",
                this);
            selectedFixedTimeStep = DefaultFixedTimeStep;
            return;
        }

        fixedTimeStepToggleGroup.allowSwitchOff = true;
        fixedStep002Toggle.group = fixedTimeStepToggleGroup;
        fixedStep001Toggle.group = fixedTimeStepToggleGroup;
        fixedStep0005Toggle.group = fixedTimeStepToggleGroup;

        float savedTimeStep = PlayerPrefs.GetFloat(
            FixedTimeStepPreferenceKey,
            DefaultFixedTimeStep);

        selectedFixedTimeStep = NormalizeFixedTimeStep(savedTimeStep);

        // Temporarily allow all toggles to be cleared before selecting the saved value.
        fixedStep002Toggle.SetIsOnWithoutNotify(false);
        fixedStep001Toggle.SetIsOnWithoutNotify(false);
        fixedStep0005Toggle.SetIsOnWithoutNotify(false);

        GetToggleForTimeStep(selectedFixedTimeStep).SetIsOnWithoutNotify(true);
        fixedTimeStepToggleGroup.allowSwitchOff = false;

        fixedStep002Toggle.onValueChanged.AddListener(OnFixedStep002Changed);
        fixedStep001Toggle.onValueChanged.AddListener(OnFixedStep001Changed);
        fixedStep0005Toggle.onValueChanged.AddListener(OnFixedStep0005Changed);
    }

    private void OnFixedStep002Changed(bool isOn)
    {
        if (isOn) SelectFixedTimeStep(0.02f);
    }

    private void OnFixedStep001Changed(bool isOn)
    {
        if (isOn) SelectFixedTimeStep(0.01f);
    }

    private void OnFixedStep0005Changed(bool isOn)
    {
        if (isOn) SelectFixedTimeStep(0.005f);
    }

    private void SelectFixedTimeStep(float timeStep)
    {
        selectedFixedTimeStep = timeStep;
        PlayerPrefs.SetFloat(FixedTimeStepPreferenceKey, selectedFixedTimeStep);

        SetStatus($"Выбран временной шаг: {selectedFixedTimeStep:0.000} с.", false);
    }

    private static float NormalizeFixedTimeStep(float value)
    {
        if (Mathf.Abs(value - 0.01f) < 0.000001f) return 0.01f;
        if (Mathf.Abs(value - 0.005f) < 0.000001f) return 0.005f;
        return DefaultFixedTimeStep;
    }

    private Toggle GetToggleForTimeStep(float timeStep)
    {
        if (Mathf.Approximately(timeStep, 0.01f)) return fixedStep001Toggle;
        if (Mathf.Approximately(timeStep, 0.005f)) return fixedStep0005Toggle;
        return fixedStep002Toggle;
    }

    private void UpdateDurationLabel(float seconds)
    {
        int roundedSeconds = Mathf.RoundToInt(seconds);
        TimeSpan duration = TimeSpan.FromSeconds(roundedSeconds);
        durationValueText.text = duration.TotalHours >= 1d
            ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00} ({roundedSeconds} с)"
            : $"{duration.Minutes:00}:{duration.Seconds:00} ({roundedSeconds} с)";
    }

    private void ChooseOutputDirectory()
    {
        string selected = null;
#if UNITY_EDITOR
        selected = EditorUtility.OpenFolderPanel(
            "Папка для CSV-файлов",
            selectedOutputDirectory,
            string.Empty);
#elif UNITY_STANDALONE_WIN
        selected = ShowWindowsFolderDialog(selectedOutputDirectory);
#else
        SetStatus("Выбор папки пока поддерживается в Unity Editor и Windows-сборке.", true);
        return;
#endif

        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        selectedOutputDirectory = Path.GetFullPath(selected);
        SimulationSessionSettings.SaveOutputDirectory(selectedOutputDirectory);
        UpdateOutputDirectoryLabel();
        SetStatus("Папка сохранения обновлена.", false);
    }

    private void StartSimulation()
    {
        if (simulationScenePaths.Count == 0)
        {
            SetStatus("Нет сцены, которую можно запустить.", true);
            return;
        }

        try
        {
            Directory.CreateDirectory(selectedOutputDirectory);
        }
        catch (Exception error)
        {
            SetStatus($"Не удалось открыть папку сохранения: {error.Message}", true);
            return;
        }

        int sceneIndex = Mathf.Clamp(sceneDropdown.value, 0, simulationScenePaths.Count - 1);
        PhysicsWorld.IntegrationMethod method =
            (PhysicsWorld.IntegrationMethod)Mathf.Clamp(
                methodDropdown.value,
                0,
                MethodDisplayNames.Length - 1);

        // PhysicsWorld uses Time.fixedDeltaTime for every simulation step
        // and writes the same value to the trajectory CSV metadata.
        Time.fixedDeltaTime = selectedFixedTimeStep;
        PlayerPrefs.SetFloat(FixedTimeStepPreferenceKey, selectedFixedTimeStep);
        PlayerPrefs.Save();

        SimulationSessionSettings.Configure(
            method,
            durationSlider.value,
            selectedOutputDirectory);

        string sceneName = Path.GetFileNameWithoutExtension(simulationScenePaths[sceneIndex]);
        SceneManager.LoadScene(sceneName);
    }

    private void OpenPlotter()
    {
        string toolsDirectory = Path.Combine(GetProjectOrApplicationRoot(), "Tools");
        string batchPath = Path.Combine(toolsDirectory, "plot_trajectory_3d.bat");
        string pythonPath = Path.Combine(toolsDirectory, "plot_trajectory_3d.py");

        try
        {
            ProcessStartInfo startInfo;
            if (Application.platform == RuntimePlatform.WindowsEditor ||
                Application.platform == RuntimePlatform.WindowsPlayer)
            {
                if (!File.Exists(batchPath))
                {
                    throw new FileNotFoundException("Не найден файл запуска графиков.", batchPath);
                }

                startInfo = new ProcessStartInfo
                {
                    FileName = batchPath,
                    Arguments = $"--initial-directory {QuoteArgument(selectedOutputDirectory)}",
                    WorkingDirectory = toolsDirectory,
                    UseShellExecute = true
                };
            }
            else
            {
                if (!File.Exists(pythonPath))
                {
                    throw new FileNotFoundException("Не найден Python-скрипт графиков.", pythonPath);
                }

                startInfo = new ProcessStartInfo
                {
                    FileName = "python3",
                    Arguments = $"{QuoteArgument(pythonPath)} --initial-directory {QuoteArgument(selectedOutputDirectory)}",
                    WorkingDirectory = toolsDirectory,
                    UseShellExecute = false
                };
            }

            Process.Start(startInfo);
            SetStatus("Открыт выбор CSV для построения графика.", false);
        }
        catch (Exception error)
        {
            SetStatus($"Не удалось запустить построение графика: {error.Message}", true);
        }
    }

    private void UpdateOutputDirectoryLabel()
    {
        outputDirectoryText.text = selectedOutputDirectory;
    }

    private void SetStatus(string message, bool isError)
    {
        statusText.text = message;
        statusText.color = isError
            ? new Color(1f, 0.45f, 0.45f)
            : new Color(0.65f, 0.75f, 0.88f);
    }

    private static string GetProjectOrApplicationRoot()
    {
        return Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
    }

    private static string GetSceneDisplayName(string scenePath)
    {
        string sceneName = Path.GetFileNameWithoutExtension(scenePath);
        return sceneName == "PendulumOnANonElasticRopeScene"
            ? "Маятник на нерастяжимой нити"
            : sceneName;
    }

    private static string QuoteArgument(string value)
    {
        return $"\"{(value ?? string.Empty).Replace("\"", "\\\"")}\"";
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    private static string ShowWindowsFolderDialog(string initialDirectory)
    {
        const string command =
            "Add-Type -AssemblyName System.Windows.Forms; " +
            "$dialog = New-Object System.Windows.Forms.FolderBrowserDialog; " +
            "$dialog.Description = 'Папка для CSV-файлов'; " +
            "$dialog.SelectedPath = [Environment]::GetEnvironmentVariable('SIMULATION_CSV_DIR'); " +
            "if ($dialog.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { " +
            "[Console]::OutputEncoding = [Text.Encoding]::UTF8; Write-Output $dialog.SelectedPath }";

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -STA -Command {QuoteArgument(command)}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        startInfo.EnvironmentVariables["SIMULATION_CSV_DIR"] = initialDirectory ?? string.Empty;

        using Process process = Process.Start(startInfo);
        if (process == null)
        {
            return null;
        }

        string result = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return result.Trim();
    }
#endif
}
