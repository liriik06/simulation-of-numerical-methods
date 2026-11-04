using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_5_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

/// <summary>
/// Works around com.unity.pipeline 0.10.0-exp.1 starting its descriptor publisher
/// too early on Unity 6000.5. The package can remove this bootstrap once its
/// OnCodeLoaded hook no longer calls AssetDatabase APIs.
/// </summary>
internal static partial class PipelineCompatibilityBootstrap
{
    private const string PipelineRuntimeAssembly = "Unity.Pipeline";
    private const string PipelineEditorAssembly = "Unity.Pipeline.Editor";

#if UNITY_6000_5_OR_NEWER
    [OnCodeLoaded]
    private static void OnCodeLoaded()
    {
        EditorApplication.delayCall += StartPipelineWhenEditorIsReady;
    }
#else
    [InitializeOnLoadMethod]
    private static void OnEditorLoaded()
    {
        EditorApplication.delayCall += StartPipelineWhenEditorIsReady;
    }
#endif

    private static void StartPipelineWhenEditorIsReady()
    {
        try
        {
            InvokeStaticMethod(
                $"Unity.Pipeline.Editor.PipelineServerStartup, {PipelineEditorAssembly}",
                "EnsureServerStarted",
                BindingFlags.Public | BindingFlags.Static);

            InvokeStaticMethod(
                $"Unity.Pipeline.PipelineDescriptorPublisher, {PipelineRuntimeAssembly}",
                "Start",
                BindingFlags.NonPublic | BindingFlags.Static);

            Debug.Log("Pipeline compatibility bootstrap: server and descriptor publisher started.");
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Pipeline compatibility bootstrap failed: {exception.GetBaseException().Message}");
        }
    }

    private static void InvokeStaticMethod(string qualifiedTypeName, string methodName, BindingFlags flags)
    {
        var type = Type.GetType(qualifiedTypeName, throwOnError: true);
        var method = type.GetMethod(methodName, flags);

        if (method == null)
            throw new MissingMethodException(type.FullName, methodName);

        method.Invoke(null, null);
    }
}
