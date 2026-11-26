using System.IO;
using UnityEngine;

/// <summary>
/// Carries the launch options from the start menu into the selected simulation scene.
/// </summary>
public static class SimulationSessionSettings
{
    private const string MethodKey = "SimulationMenu.IntegrationMethod";
    private const string DurationKey = "SimulationMenu.DurationSeconds";
    private const string OutputDirectoryKey = "SimulationMenu.OutputDirectory";

    private static bool hasPendingConfiguration;
    private static PhysicsWorld.IntegrationMethod pendingMethod;
    private static float pendingDuration;
    private static string pendingOutputDirectory;

    public static PhysicsWorld.IntegrationMethod SavedMethod =>
        (PhysicsWorld.IntegrationMethod)Mathf.Clamp(
            PlayerPrefs.GetInt(MethodKey, (int)PhysicsWorld.IntegrationMethod.SymplecticEuler),
            0,
            System.Enum.GetValues(typeof(PhysicsWorld.IntegrationMethod)).Length - 1);

    public static float SavedDuration => Mathf.Clamp(
        PlayerPrefs.GetFloat(DurationKey, 10f),
        5f,
        3600f);

    public static string SavedOutputDirectory
    {
        get
        {
            string fallback = Path.Combine(
                Application.persistentDataPath,
                "NumericalMethodTrajectories");
            return PlayerPrefs.GetString(OutputDirectoryKey, fallback);
        }
    }

    public static void Configure(
        PhysicsWorld.IntegrationMethod method,
        float durationSeconds,
        string outputDirectory)
    {
        pendingMethod = method;
        pendingDuration = Mathf.Clamp(durationSeconds, 5f, 3600f);
        pendingOutputDirectory = outputDirectory;
        hasPendingConfiguration = true;

        PlayerPrefs.SetInt(MethodKey, (int)pendingMethod);
        PlayerPrefs.SetFloat(DurationKey, pendingDuration);
        PlayerPrefs.SetString(OutputDirectoryKey, pendingOutputDirectory ?? string.Empty);
        PlayerPrefs.Save();
    }

    public static void SaveOutputDirectory(string outputDirectory)
    {
        PlayerPrefs.SetString(OutputDirectoryKey, outputDirectory ?? string.Empty);
        PlayerPrefs.Save();
    }

    public static bool TryApplyTo(PhysicsWorld world)
    {
        if (!hasPendingConfiguration || world == null)
        {
            return false;
        }

        world.method = pendingMethod;
        world.autoStopAfterDuration = true;
        world.experimentDuration = pendingDuration;
        world.outputDirectoryPath = pendingOutputDirectory;
        hasPendingConfiguration = false;
        return true;
    }
}
