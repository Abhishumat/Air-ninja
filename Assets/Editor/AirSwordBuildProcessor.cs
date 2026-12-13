using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Bundles PhoneController/ automatically on every build and provides a 1-click menu
/// to produce a sharable Windows folder, portable .zip, and standalone FruitNinja-Setup.exe installer.
/// </summary>
public sealed class AirSwordBuildProcessor : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        string outputPath = report.summary.outputPath;
        if (string.IsNullOrEmpty(outputPath)) return;

        string buildDir = Directory.Exists(outputPath) ? outputPath : Path.GetDirectoryName(outputPath);
        if (string.IsNullOrEmpty(buildDir)) return;

        CopyPhoneControllerInto(buildDir);
    }

    [MenuItem("Tools/Fruit Ninja/Build Windows Release (EXE + ZIP + Setup)")]
    public static void BuildWindowsRelease()
    {
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        if (projectRoot == null) return;

        string buildsRoot = Path.Combine(projectRoot.FullName, "Builds");
        string winDir = Path.Combine(buildsRoot, "Windows");
        string exePath = Path.Combine(winDir, "Fruit Ninja.exe");

        if (Directory.Exists(winDir))
        {
            Directory.Delete(winDir, true);
        }
        Directory.CreateDirectory(winDir);

        var scenes = new List<string>();
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.enabled && !string.IsNullOrEmpty(s.path))
            {
                scenes.Add(s.path);
            }
        }
        if (scenes.Count == 0)
        {
            Debug.LogError("[AirSwordBuildProcessor] No enabled scenes in Build Settings.");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog("Build Failed", "No enabled scenes in Build Settings.", "OK");
            }
            return;
        }

        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.CompressWithLz4HC
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[AirSwordBuildProcessor] Unity build finished with result: {report.summary.result}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog("Build Failed", $"Unity build finished with result: {report.summary.result}", "OK");
            }
            return;
        }

        PackageBuiltFolder(winDir, buildsRoot);
    }

    [MenuItem("Tools/Fruit Ninja/Package Existing Builds\\Windows -> ZIP + Setup")]
    public static void PackageExistingWindowsBuild()
    {
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        if (projectRoot == null) return;

        string buildsRoot = Path.Combine(projectRoot.FullName, "Builds");
        string winDir = Path.Combine(buildsRoot, "Windows");
        if (!Directory.Exists(winDir) || !File.Exists(Path.Combine(winDir, "Fruit Ninja.exe")))
        {
            EditorUtility.DisplayDialog("Not Found", $"No existing build found at:\n{winDir}", "OK");
            return;
        }

        CopyPhoneControllerInto(winDir);
        PackageBuiltFolder(winDir, buildsRoot);
    }

    private static void CopyPhoneControllerInto(string buildDir)
    {
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        if (projectRoot == null) return;

        string srcFolder = Path.Combine(projectRoot.FullName, "PhoneController");
        if (!Directory.Exists(srcFolder))
        {
            Debug.LogWarning($"[AirSwordBuildProcessor] Source PhoneController folder not found at: {srcFolder}");
            return;
        }

        string dstFolder = Path.Combine(buildDir, "PhoneController");
        Directory.CreateDirectory(dstFolder);

        string[] filesToCopy = { "sword.html", "cert.pfx", "cert.pem", "key.pem", "bridge.py" };
        int copied = 0;
        for (int i = 0; i < filesToCopy.Length; i++)
        {
            string srcFile = Path.Combine(srcFolder, filesToCopy[i]);
            if (File.Exists(srcFile))
            {
                File.Copy(srcFile, Path.Combine(dstFolder, filesToCopy[i]), overwrite: true);
                copied++;
            }
        }

        Debug.Log($"[AirSwordBuildProcessor] Bundled {copied} PhoneController file(s) into {dstFolder}");
    }

    private static void PackageBuiltFolder(string winDir, string buildsRoot)
    {
        // Remove Unity's *_DoNotShip debug folders so the distributed package stays small and clean
        foreach (string sub in Directory.GetDirectories(winDir))
        {
            string name = Path.GetFileName(sub);
            if (name.IndexOf("DoNotShip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("ButDontShip", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try { Directory.Delete(sub, true); } catch { }
            }
        }

        string zipPath = Path.Combine(buildsRoot, "FruitNinja-Windows.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(winDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: false);
        Debug.Log($"[AirSwordBuildProcessor] Created portable archive: {zipPath}");

        string setupExePath = Path.Combine(buildsRoot, "FruitNinja-Setup.exe");
        bool setupOk = TryBuildSelfExtractingInstaller(zipPath, setupExePath);

        string revealTarget = setupOk && File.Exists(setupExePath) ? setupExePath : zipPath;
        if (!Application.isBatchMode)
        {
            EditorUtility.RevealInFinder(revealTarget);
            EditorUtility.DisplayDialog(
                "Windows Release Ready",
                setupOk
                    ? $"Created:\n• Folder: {winDir}\n• Portable ZIP: {zipPath}\n• Single-file Installer: {setupExePath}"
                    : $"Created:\n• Folder: {winDir}\n• Portable ZIP: {zipPath}\n\n(Setup.exe skipped: .NET Framework csc.exe not found.)",
                "OK"
            );
        }
    }

    private static bool TryBuildSelfExtractingInstaller(string payloadZipPath, string outputExePath)
    {
        string cscPath = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe";
        if (!File.Exists(cscPath)) return false;

        string tempStubCs = Path.Combine(Path.GetTempPath(), "FruitNinjaSetupStub.cs");
        File.WriteAllText(tempStubCs, InstallerStubSource);

        if (File.Exists(outputExePath)) File.Delete(outputExePath);

        string args =
            $"/nologo /target:winexe /out:\"{outputExePath}\" " +
            "/r:System.Windows.Forms.dll " +
            "/r:System.IO.Compression.dll " +
            "/r:System.IO.Compression.FileSystem.dll " +
            "/r:Microsoft.CSharp.dll " +
            $"/res:\"{payloadZipPath}\",payload.zip " +
            $"\"{tempStubCs}\"";

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = cscPath,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                if (p.ExitCode != 0)
                {
                    Debug.LogWarning($"[AirSwordBuildProcessor] Installer compile failed: {stdout}\n{stderr}");
                    return false;
                }
            }
            Debug.Log($"[AirSwordBuildProcessor] Created standalone installer: {outputExePath}");
            return File.Exists(outputExePath);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AirSwordBuildProcessor] Installer build error: {ex.Message}");
            return false;
        }
        finally
        {
            try { if (File.Exists(tempStubCs)) File.Delete(tempStubCs); } catch { }
        }
    }

    private const string InstallerStubSource = @"
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;

static class FruitNinjaSetup
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        string defaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ""Programs"",
            ""Fruit Ninja""
        );

        using (var dlg = new FolderBrowserDialog())
        {
            dlg.Description = ""Choose where to install Fruit Ninja (Air Ninja):"";
            dlg.SelectedPath = defaultDir;
            if (dlg.ShowDialog() != DialogResult.OK) return;

            string targetDir = Path.GetFullPath(dlg.SelectedPath);
            string targetPrefix = targetDir.EndsWith(Path.DirectorySeparatorChar.ToString())
                ? targetDir
                : targetDir + Path.DirectorySeparatorChar;

            try
            {
                Cursor.Current = Cursors.WaitCursor;
                Directory.CreateDirectory(targetDir);

                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(""payload.zip""))
                using (var arch = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    foreach (var entry in arch.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string outPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
                        if (!outPath.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                        entry.ExtractToFile(outPath, true);
                    }
                }
            }
            catch (Exception ex)
            {
                Cursor.Current = Cursors.Default;
                MessageBox.Show(""Install failed:\n"" + ex.Message, ""Fruit Ninja Setup"", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }

            string exePath = Path.Combine(targetDir, ""Fruit Ninja.exe"");
            TryCreateShortcut(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ""Fruit Ninja.lnk""),
                exePath,
                targetDir
            );
            TryCreateShortcut(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ""Fruit Ninja.lnk""),
                exePath,
                targetDir
            );

            if (MessageBox.Show(
                ""Fruit Ninja installed to:\n"" + targetDir + ""\n\nDesktop & Start Menu shortcuts created.\nLaunch now?"",
                ""Fruit Ninja Setup"",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information) == DialogResult.Yes && File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = targetDir });
            }
        }
    }

    static void TryCreateShortcut(string lnkPath, string targetExe, string workDir)
    {
        try
        {
            string dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            Type t = Type.GetTypeFromProgID(""WScript.Shell"");
            dynamic shell = Activator.CreateInstance(t);
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = targetExe;
            sc.WorkingDirectory = workDir;
            sc.Save();
        }
        catch { }
    }
}
";
}
