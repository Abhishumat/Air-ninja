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
    [SerializeField] private string pythonExecutable = "python";
    [SerializeField] private string relativeScriptPath = "PhoneController/bridge.py";
    [SerializeField] private int serverPort = 8443;
    [SerializeField] private bool autoStartOnLaunch = true;

    private Process bridgeProcess;
    private string currentUrl;
    private string statusText = "Starting Air Sword server...";
    private readonly object statusLock = new object();

    public string CurrentUrl
    {
        get { lock (statusLock) return currentUrl; }
    }

    public string StatusText
    {
        get { lock (statusLock) return statusText; }
    }

    public bool IsRunning => bridgeProcess != null && !bridgeProcess.HasExited;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        string lanIp = GetLocalLanIp();
        currentUrl = $"https://{lanIp}:{serverPort}/sword.html";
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

        string scriptPath = ResolveScriptPath();
        if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath))
        {
            SetStatus($"Air Sword script not found: {relativeScriptPath}");
            Debug.LogWarning($"[AirSwordBridge] Could not find bridge script at '{scriptPath}'.", this);
            return;
        }

        string workingDir = Path.GetDirectoryName(scriptPath);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = pythonExecutable,
                Arguments = $"-u \"{scriptPath}\"",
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

    public void StopBridge()
    {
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

        // Parse: "Open on your phone(s): https://192.168.x.x:8443/sword.html"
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

    private string ResolveScriptPath()
    {
        // Works in Editor and standalone builds placed next to PhoneController/
        DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
        if (projectRoot != null)
        {
            string candidate = Path.Combine(projectRoot.FullName, relativeScriptPath);
            if (File.Exists(candidate)) return candidate;
        }

        string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), relativeScriptPath);
        return cwdCandidate;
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
