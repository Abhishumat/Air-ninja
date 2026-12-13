using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Automatically launches PhoneController/bridge.py when the game starts
/// and exposes the phone Air Sword URL for in-game UI display.
/// </summary>
public class AirSwordBridge : MonoBehaviour
{
    public static AirSwordBridge Instance { get; private set; }

    [Header("Bridge Configuration")]
    [Tooltip("Run the built-in C# HTTPS/WebSocket server inside Unity (no Python required for exported builds).")]
    [SerializeField] private bool useBuiltInServer = true;
    [SerializeField] private string pythonExecutable = "python";
    [SerializeField] private string relativeScriptPath = "PhoneController/bridge.py";
    [SerializeField] private string relativePfxPath = "PhoneController/cert.pfx";
    [SerializeField] private string relativeHtmlPath = "PhoneController/sword.html";
    [SerializeField] private int serverPort = 8443;
    [Tooltip("Leave empty to use this PC's built-in <MachineName>.local hostname (handled natively by Windows mDNS).")]
    [SerializeField] private string hostAlias = "";
    [SerializeField] private bool autoStartOnLaunch = true;

    private AirSwordNativeServer nativeServer;
    private Process bridgeProcess;
    private string currentUrl;
    private string fallbackIpUrl;
    private string statusText = "Starting Air Sword server...";
    private readonly object statusLock = new object();

    public string CurrentUrl
    {
        get { lock (statusLock) return currentUrl; }
    }

    public string FallbackIpUrl
    {
        get { lock (statusLock) return fallbackIpUrl; }
    }

    public string StatusText
    {
        get { lock (statusLock) return statusText; }
    }

    public bool IsRunning => (nativeServer != null && nativeServer.IsRunning) || (bridgeProcess != null && !bridgeProcess.HasExited);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        string lanIp = GetLocalLanIp();
        fallbackIpUrl = $"https://{lanIp}:{serverPort}";

        string host = GetNormalizedAlias();
        if (string.IsNullOrEmpty(host))
        {
            host = lanIp;
        }
        currentUrl = $"https://{host}:{serverPort}";
    }

    private void Start()
    {
        if (autoStartOnLaunch)
        {
            StartBridge();
        }
    }

    private void OnDestroy()
    {
        StopBridge();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        StopBridge();
    }

    public void StartBridge()
    {
        if (IsRunning) return;

        if (useBuiltInServer && TryStartNativeServer())
        {
            return;
        }

        string scriptPath = ResolveRelativeFile(relativeScriptPath);
        if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath))
        {
            SetStatus($"Air Sword script not found: {relativeScriptPath}");
            Debug.LogWarning($"[AirSwordBridge] Could not find bridge script at '{scriptPath}'.", this);
            return;
        }

        string workingDir = Path.GetDirectoryName(scriptPath);

        try
        {
            string aliasArg = GetNormalizedAlias();
            string args = string.IsNullOrEmpty(aliasArg)
                ? $"-u \"{scriptPath}\" --port {serverPort}"
                : $"-u \"{scriptPath}\" --port {serverPort} --alias \"{aliasArg}\"";

            var psi = new ProcessStartInfo
            {
                FileName = pythonExecutable,
                Arguments = args,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            bridgeProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
            bridgeProcess.OutputDataReceived += OnOutputReceived;
            bridgeProcess.ErrorDataReceived += OnErrorReceived;

            if (bridgeProcess.Start())
            {
                bridgeProcess.BeginOutputReadLine();
                bridgeProcess.BeginErrorReadLine();
                SetStatus($"Open on phone: {CurrentUrl}");
                Debug.Log($"[AirSwordBridge] Started bridge.py -> {CurrentUrl}");
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to start Python bridge ({ex.Message})");
            Debug.LogError($"[AirSwordBridge] Failed to start bridge.py: {ex.Message}", this);
        }
    }

    private bool TryStartNativeServer()
    {
        string pfxPath = ResolveRelativeFile(relativePfxPath);
        string htmlPath = ResolveRelativeFile(relativeHtmlPath);
        if (string.IsNullOrEmpty(pfxPath) || !File.Exists(pfxPath) ||
            string.IsNullOrEmpty(htmlPath) || !File.Exists(htmlPath))
        {
            return false;
        }

        try
        {
            nativeServer = new AirSwordNativeServer(
                serverPort,
                pfxPath,
                htmlPath,
                packet => PlayerBladeManager.Instance?.EnqueuePacket(packet),
                msg => Debug.Log(msg)
            );

            if (nativeServer.Start(out string err))
            {
                SetStatus($"Open on phone: {CurrentUrl}");
                Debug.Log($"[AirSwordBridge] Built-in C# HTTPS/WSS server active -> {CurrentUrl} (Fallback: {FallbackIpUrl})");
                return true;
            }

            if (!string.IsNullOrEmpty(err) && err.IndexOf("10048", StringComparison.Ordinal) >= 0)
            {
                SetStatus($"Server active: {CurrentUrl}");
                Debug.LogWarning($"[AirSwordBridge] Built-in server skipped: {err}");
                nativeServer.Dispose();
                nativeServer = null;
                return true;
            }

            Debug.LogWarning($"[AirSwordBridge] Built-in server failed ({err}); falling back to Python bridge.");
            nativeServer.Dispose();
            nativeServer = null;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AirSwordBridge] Built-in server error ({ex.Message}); falling back to Python bridge.");
            nativeServer?.Dispose();
            nativeServer = null;
        }
        return false;
    }

    public void StopBridge()
    {
        if (nativeServer != null)
        {
            try { nativeServer.Dispose(); }
            catch (Exception ex) { Debug.LogWarning($"[AirSwordBridge] Error stopping built-in server: {ex.Message}"); }
            nativeServer = null;
        }

        if (bridgeProcess == null) return;

        try
        {
            if (!bridgeProcess.HasExited)
            {
                bridgeProcess.Kill();
                bridgeProcess.WaitForExit(500);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AirSwordBridge] Error stopping bridge process: {ex.Message}");
        }
        finally
        {
            bridgeProcess.Dispose();
            bridgeProcess = null;
        }
    }

    private void OnOutputReceived(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Data)) return;

        // Parse primary URL line: "Open on your phone(s): https://airsword.local:8443"
        if (!e.Data.StartsWith("Open on your phone", StringComparison.OrdinalIgnoreCase)) return;

        int idx = e.Data.IndexOf("https://", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            string url = e.Data.Substring(idx).Trim();
            lock (statusLock)
            {
                currentUrl = url;
                statusText = $"Open on phone: {url}";
            }
        }
    }

    private void OnErrorReceived(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Data)) return;

        if (e.Data.IndexOf("10048", StringComparison.Ordinal) >= 0 ||
            e.Data.IndexOf("address already in use", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            SetStatus($"Server active: {CurrentUrl}");
        }
        else if (e.Data.IndexOf("ModuleNotFoundError", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            SetStatus("Missing Python package (pip install websockets)");
        }
    }

    private void SetStatus(string text)
    {
        lock (statusLock)
        {
            statusText = text;
        }
    }

    private string ResolveRelativeFile(string relativePath)
    {
        // Works in Editor and standalone builds placed next to PhoneController/
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        if (projectRoot != null)
        {
            string candidate = Path.Combine(projectRoot.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
        }

        string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), relativePath);
        return cwdCandidate;
    }

    private string GetNormalizedAlias()
    {
        string raw = string.IsNullOrWhiteSpace(hostAlias) ? Environment.MachineName : hostAlias;
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string clean = raw.Trim().TrimEnd('.').ToLowerInvariant();
        if (!clean.Contains("."))
        {
            clean += ".local";
        }
        return clean;
    }

    private static string GetLocalLanIp()
    {
        try
        {
            using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
            {
                socket.Connect("8.8.8.8", 80);
                if (socket.LocalEndPoint is IPEndPoint endPoint)
                {
                    return endPoint.Address.ToString();
                }
            }
        }
        catch
        {
            // Fallback below
        }
        return "127.0.0.1";
    }
}
