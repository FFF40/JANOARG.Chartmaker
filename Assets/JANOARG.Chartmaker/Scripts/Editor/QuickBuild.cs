using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using UnityEditor;
using UnityEngine;

namespace JANOARG.Chartmaker.Editor
{

    public class QuickBuild
    {

#if UNITY_EDITOR_LINUX
        [DllImport("libc", SetLastError = true)]
        private static extern int chmod(string pathname, int mode);
#endif

        [MenuItem("JANOARG/Quick Build", priority = 1000)]
        public static void Build()
        {
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath)!, "Builds");

            if (Directory.Exists(path)) Directory.Delete(path, true);
            Directory.CreateDirectory(path);

            // Build for Windows
            BuildPipeline.BuildPlayer(new BuildPlayerOptions()
            {
                locationPathName = Path.Combine(path, "Chartmaker-win-x86_64/Chartmaker.exe"),
                target = BuildTarget.StandaloneWindows64
            });

            // Build for Linux
            BuildPipeline.BuildPlayer(new BuildPlayerOptions()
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

            // Zip files
#if UNITY_EDITOR_LINUX
            string scriptPath = Path.Combine(path, "zip.sh");
            File.AppendAllLines(scriptPath, new string[] {
                "#!/bin/bash",
                "cd " + path.Replace(" ", "\\ "),
                "tar -czvf Chartmaker-linux-x86_64.tar.gz Chartmaker-linux-x86_64/"
                    + " --exclude \"Chartmaker-linux-x86_64/*_DoNotShip/\"",
            });

            chmod(scriptPath, Convert.ToInt32("755", 8));

            var process = new Process()
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/bin/bash",
                    Arguments = $"-c {scriptPath.Replace(" ", "\\\\\\ ")}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            };
            process.Start();
            UnityEngine.Debug.Log(process.StandardOutput.ReadToEnd());
            UnityEngine.Debug.Log(process.StandardError.ReadToEnd());
            process.WaitForExit();
            UnityEngine.Debug.Log("zip exit code = " + process.ExitCode);
            if (process.ExitCode == 0)
            {
                File.Delete(scriptPath);
            }
            else
            {
                UnityEngine.Debug.LogWarning("zip.sh execution failed - please run the script file manually");
            }
#endif

            BuildInstaller(version, Path.Combine(path, $"Chartmaker-win_x86_64-{version}-Installer.msi"));

            Application.OpenURL("file://" + path);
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
            string installerDir = Path.Combine(Path.GetDirectoryName(Application.dataPath)!, "Assets", "Scripts", "Editor", "Installer~");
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
                UnityEngine.Debug.LogWarning("Installer build is only supported on Windows and Linux.");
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

                if (log.Length > 0) UnityEngine.Debug.Log(log.ToString());
                if (process.ExitCode != 0)
                {
                    throw new Exception(Path.GetFileName(fileName) + " failed with exit code " + process.ExitCode);
                }
            }
        }
    }
}