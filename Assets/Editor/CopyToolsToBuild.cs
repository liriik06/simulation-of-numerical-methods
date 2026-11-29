#if UNITY_EDITOR

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class CopyToolsToBuild : IPostprocessBuildWithReport
{
    // Вызывается после завершения сборки Unity.
    public int callbackOrder => 1000;

    public void OnPostprocessBuild(BuildReport report)
    {
        // Работаем только с Windows-сборками.
        if (report.summary.platform != BuildTarget.StandaloneWindows &&
            report.summary.platform != BuildTarget.StandaloneWindows64)
        {
            return;
        }

        // Путь к Tools в корне проекта Unity.
        string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;

        if (string.IsNullOrEmpty(projectRoot))
        {
            Debug.LogError("Не удалось определить корневую папку проекта.");
            return;
        }

        string sourceDirectory = Path.Combine(projectRoot, "Tools");

        // Папка, в которой находится собранный .exe.
        string buildDirectory = Path.GetDirectoryName(
            report.summary.outputPath);

        if (string.IsNullOrEmpty(buildDirectory))
        {
            Debug.LogError("Не удалось определить папку сборки.");
            return;
        }

        // Папка назначения рядом с .exe.
        string destinationDirectory = Path.Combine(
            buildDirectory, "Tools");

        // Проверяем наличие исходной папки.
        if (!Directory.Exists(sourceDirectory))
        {
            Debug.LogError(
                $"Не найдена исходная папка Tools: {sourceDirectory}");
            return;
        }

        try
        {
            // Удаляем предыдущую копию, чтобы в сборке
            // не оставались устаревшие файлы.
            if (Directory.Exists(destinationDirectory))
            {
                Directory.Delete(destinationDirectory, true);
            }

            // Копируем всю папку вместе с содержимым.
            CopyDirectory(sourceDirectory, destinationDirectory);

            Debug.Log(
                $"Папка Tools успешно скопирована в сборку: " +
                destinationDirectory);
        }
        catch (Exception error)
        {
            Debug.LogError(
                $"Ошибка копирования Tools: {error.Message}");
        }
    }

    private static void CopyDirectory(
        string sourceDirectory,
        string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        // Копируем файлы текущей папки.
        foreach (string file in Directory.GetFiles(sourceDirectory))
        {
            string fileName = Path.GetFileName(file);

            string destinationFile = Path.Combine(
                destinationDirectory, fileName);

            File.Copy(file, destinationFile, true);
        }

        // Рекурсивно копируем вложенные папки.
        foreach (string directory in Directory.GetDirectories(sourceDirectory))
        {
            string directoryName = Path.GetFileName(directory);

            string destinationSubdirectory = Path.Combine(
                destinationDirectory, directoryName);

            CopyDirectory(directory, destinationSubdirectory);
        }
    }
}

#endif