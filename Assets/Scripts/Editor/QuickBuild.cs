using UnityEditor;
using UnityEngine;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using Debug = UnityEngine.Debug;
public class QuickBuild
{
    [MenuItem("JANOARG/Quick Build", priority = 1000)]
    public static void Build()
    {
        string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds");

        if (Directory.Exists(path)) Directory.Delete(path, true);
        Directory.CreateDirectory(path);

        // Build for Android
        DoBuildPlayer(new BuildPlayerOptions()
        {
            locationPathName = Path.Combine(path, "Chartmaker-android-arm64.apk"),
            target = BuildTarget.Android
        });

        // Build for Windows
        BuildWindows(path);

        // Build for Linux
        DoBuildPlayer(new BuildPlayerOptions()
        {
            locationPathName = Path.Combine(path, "Chartmaker-linux-x86_64/Chartmaker.x86_64"),
            target = BuildTarget.StandaloneLinux64
        });

        string version = PlayerSettings.bundleVersion;
        if (string.IsNullOrEmpty(version)) version = "0.0.0";

        EditorUtility.DisplayProgressBar("Compressing build files", "Creating portable zip...", 0.1f);
        CreatePortableZip(
            Path.Combine(path, "Chartmaker-win-x86_64"),
            Path.Combine(path, $"Chartmaker-win_x86_64-{version}-Portable.zip"));
        EditorUtility.ClearProgressBar();

#if UNITY_EDITOR_LINUX
        string scriptPath = Path.Combine(path, "zip.sh");

        EditorUtility.DisplayProgressBar("Compressing build files", "Creating zip.sh...", 0);
        File.WriteAllLines(scriptPath, new string[] {
                "#!/bin/bash",
                "cd " + path.Replace(" ", "\\ "),
                "tar -czvf Chartmaker-linux-x86_64.tar.gz Chartmaker-linux-x86_64/",
            });

        var process = new Process()
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"-c \"chmod 755 {scriptPath.Replace("\"", "\\\"").Replace(" ", "\\ ")}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            }
        };
        EditorUtility.DisplayProgressBar("Compressing build files", "Creating zip.sh...", 0.01f);
        process.Start();
        EditorUtility.DisplayProgressBar("Compressing build files", "Creating zip.sh...", 0.02f);
        process.WaitForExit();

        EditorUtility.DisplayProgressBar("Compressing build files", "Starting zip.sh...", 0.1f);

        process = new Process()
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"-c \"{scriptPath.Replace("\"", "\\\"").Replace(" ", "\\ ")}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            }
        };
        string message = "Running zip.sh...";
        process.OutputDataReceived += (obj, args) =>
        {
            message = args.Data;
        };
        process.ErrorDataReceived += (obj, args) =>
        {
            message = args.Data;
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        while (!process.HasExited)
        {
            EditorUtility.DisplayProgressBar("Compressing build files", message, 0.2f);
        }
        Debug.Log("zip exit code = " + process.ExitCode);
        if (process.ExitCode == 0) File.Delete(scriptPath);
        else Debug.LogWarning("zip.sh execution failed - please run the script file manually");

        EditorUtility.ClearProgressBar();
#endif

        BuildInstaller(version, Path.Combine(path, $"Chartmaker-win_x86_64-{version}-Installer.msi"));

        Application.OpenURL("file://" + path);
    }

    /// <summary>
    /// Builds the Windows player on its own, without the Android and Linux builds and
    /// without wiping the rest of the output folder.
    /// </summary>
    [MenuItem("JANOARG/Quick Build (Windows only)", priority = 1001)]
    public static void BuildWindowsOnly()
    {
        string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds");

        Directory.CreateDirectory(path);

        BuildWindows(path);
    }

    static void BuildWindows(string path)
    {
        DoBuildPlayer(new BuildPlayerOptions()
        {
            locationPathName = Path.Combine(path, "Chartmaker-win-x86_64/Chartmaker.exe"),
            target = BuildTarget.StandaloneWindows64
        });
    }

    static void DoBuildPlayer(BuildPlayerOptions options)
    {
        try
        {
            EditorUtility.DisplayProgressBar("Building", "Building for " + options.target, 0);

            // BuildPlayerOptions.scenes defaults to empty rather than null, and an empty
            // list makes the build fail with "Cannot build untitled scene" instead of
            // falling back to the enabled scenes in the build settings. So the list is
            // filled in here.
            if (options.scenes == null || options.scenes.Length == 0)
            {
                options.scenes = System.Linq.Enumerable
                    .Where(EditorBuildSettings.scenes, scene => scene.enabled)
                    .Select(scene => scene.path)
                    .ToArray();
            }

            Debug.Log("Building " + options.target + " with scenes: " + string.Join(", ", options.scenes));

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new System.Exception("There was an error trying to build for " + options.target);
            }
        }
        finally
        {

            EditorUtility.ClearProgressBar();
        }
    }

    static void CreatePortableZip(string source, string destination)
    {
        if (File.Exists(destination)) File.Delete(destination);

        using (var archive = ZipFile.Open(destination, ZipArchiveMode.Create))
        {
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                if (relative.Contains("_DoNotShip")) continue;
                archive.CreateEntryFromFile(file, relative.Replace('\\', '/'), System.IO.Compression.CompressionLevel.Optimal);
            }
        }
    }

    static void BuildInstaller(string version, string output)
    {
        string installerDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets", "Scripts", "Editor", "Installer~");
        try
        {
#if UNITY_EDITOR_WIN
            string script = Path.Combine(installerDir, "build-msi.ps1");
            RunProcess(
                "powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Version \"{version}\" -Output \"{output}\"",
                installerDir);
#elif UNITY_EDITOR_LINUX
            string script = Path.Combine(installerDir, "build-msi.sh");
            RunProcess(
                "/bin/bash",
                $"\"{script}\" \"{version}\" \"{output}\"",
                installerDir);
#else
            Debug.LogWarning("Installer build is only supported on Windows and Linux.");
#endif
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    static void RunProcess(string fileName, string arguments, string workingDirectory)
    {
        var log = new System.Text.StringBuilder();
        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            process.OutputDataReceived += (obj, args) =>
            {
                if (args.Data != null) lock (log) log.AppendLine(args.Data);
            };
            process.ErrorDataReceived += (obj, args) =>
            {
                if (args.Data != null) lock (log) log.AppendLine(args.Data);
            };

            EditorUtility.DisplayProgressBar("Building installer", "Running " + Path.GetFileName(fileName) + "...", 0.5f);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            process.WaitForExit();

            if (log.Length > 0) Debug.Log(log.ToString());
            if (process.ExitCode != 0)
            {
                throw new System.Exception(Path.GetFileName(fileName) + " failed with exit code " + process.ExitCode);
            }
        }
    }
}