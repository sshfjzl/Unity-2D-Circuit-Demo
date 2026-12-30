using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;
public static class CodexBatchBuild
{
    public static void BuildWindows()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string name = new DirectoryInfo(project).Name;
        string outputDir = Path.Combine(project, "Build");
        Directory.CreateDirectory(outputDir);
        string output = Path.Combine(outputDir, name + ".exe");
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes),
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        Debug.Log("Codex build started: " + output);
        BuildReport report = BuildPipeline.BuildPlayer(options);
        Debug.Log("Codex build result: " + report.summary.result + " size=" + report.summary.totalSize + " bytes");
        if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        EditorApplication.Exit(0);
    }
}
