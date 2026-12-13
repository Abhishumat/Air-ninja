using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>
/// Receives air-sword gyro packets over UDP and spawns/drives one Blade per unique phone playerId.
/// </summary>
public class PlayerBladeManager : MonoBehaviour
{
    public static PlayerBladeManager Instance { get; private set; }

    [Header("Network")]
    [SerializeField] private int udpPort = 5005;

    [Header("Blade Spawning")]
    [Tooltip("Optional Blade template/prefab. If unset, uses the scene's existing Blade.")]
    [SerializeField] private Blade bladeTemplate;
    [SerializeField] private Color[] playerColors = { Color.cyan, Color.magenta, Color.yellow, Color.green };

    [Header("Air Sword Gyro Tuning")]
    [SerializeField] private float gyroSensitivity = 0.025f;
    [SerializeField] private float gyroDeadzone = 2f;
    [SerializeField] private float activeThreshold = 3f;
    [SerializeField] private float playerTimeoutSeconds = 30f;

    public struct PlayerCursorInfo
    {
        public string playerId;
        public Vector2 normalizedPos;
        public Color color;
        public bool activeSwipe;
    }

    public struct LobbyPlayerInfo
    {
        public string playerId;
        public string displayName;
        public Color color;
    }

    private class PlayerState
    {
        public Blade blade;
        public Color color;
        public string displayName;
        public Vector2 cursor = new Vector2(0.5f, 0.5f);
        public float lastSeenTime;
        public bool pendingBegin;
        public bool pendingUpdate;
        public bool pendingEnd;
        public bool uiSwipePulse;
    }

    private readonly Dictionary<string, PlayerState> players = new Dictionary<string, PlayerState>();
    private readonly ConcurrentQueue<string> packetQueue = new ConcurrentQueue<string>();

    private UdpClient udpClient;
    private Thread receiveThread;
    private volatile bool running;
    private bool bladesEnabled = true;
    private int nextColorIndex;

    public int ConnectedPlayerCount => players.Count;

    public void EnqueuePacket(string packet)
    {
        if (!string.IsNullOrEmpty(packet))
        {
            packetQueue.Enqueue(packet);
        }
    }

    public Color GetPlayerColor(string playerId)
    {
        if (!string.IsNullOrEmpty(playerId) && players.TryGetValue(playerId, out PlayerState st))
        {
            return st.color;
        }
        return Color.white;
    }

    public string GetPlayerDisplayName(string playerId)
    {
        if (!string.IsNullOrEmpty(playerId) && players.TryGetValue(playerId, out PlayerState st) && !string.IsNullOrEmpty(st.displayName))
        {
            return st.displayName;
        }
        return string.Empty;
    }

    public void GetLobbyPlayers(List<LobbyPlayerInfo> results)
    {
        results.Clear();
        int idx = 1;
        foreach (var kvp in players)
        {
            string fallback = $"P{idx}";
            string name = !string.IsNullOrEmpty(kvp.Value.displayName) ? kvp.Value.displayName : fallback;
            results.Add(new LobbyPlayerInfo
            {
                playerId = kvp.Key,
                displayName = name,
                color = kvp.Value.color
            });
            idx++;
        }
    }

    public void GetConnectedPlayerIds(List<string> results)
    {
        results.Clear();
        foreach (var kvp in players)
        {
            results.Add(kvp.Key);
        }
    }

    public void GetConnectedCursors(List<PlayerCursorInfo> results, bool consumeSwipePulse = true)
    {
        results.Clear();
        foreach (var kvp in players)
        {
            results.Add(new PlayerCursorInfo
            {
                playerId = kvp.Key,
                normalizedPos = kvp.Value.cursor,
                color = kvp.Value.color,
                activeSwipe = kvp.Value.uiSwipePulse
            });
            if (consumeSwipePulse)
            {
                kvp.Value.uiSwipePulse = false;
            }
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        if (bladeTemplate == null)
        {
            bladeTemplate = FindAnyObjectByType<Blade>();
        }

        if (AirSwordBridge.Instance == null && GetComponent<AirSwordBridge>() == null)
        {
            gameObject.AddComponent<AirSwordBridge>();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnEnable()
    {
        try
        {
            udpClient = new UdpClient(udpPort);
            running = true;
            receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
            receiveThread.Start();
        }
        catch (SocketException ex)
        {
            running = false;
            udpClient = null;
            Debug.LogWarning($"[PlayerBladeManager] Could not bind UDP port {udpPort} ({ex.Message}). Another instance may already be running.");
        }
    }

    private void OnDisable()
    {
        running = false;
        udpClient?.Close();
        receiveThread?.Join(200);
    }

    public void SetAllBladesEnabled(bool enabled)
    {
        bladesEnabled = enabled;
        foreach (PlayerState state in players.Values)
        {
            if (state.blade != null)
            {
                state.blade.enabled = enabled;
            }
        }
    }

    private void ReceiveLoop()
    {
        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
        while (running)
        {
            try
            {
                byte[] data = udpClient.Receive(ref remote);
                packetQueue.Enqueue(Encoding.UTF8.GetString(data));
            }
            catch (SocketException)
            {
                break;
            }
        }
    }

    private void Update()
    {
        while (packetQueue.TryDequeue(out string packet))
        {
            ProcessPacket(packet);
        }

        // Apply coalesced movement once per frame so Blade.UpdateNormalizedSlice computes accurate frame velocity
        foreach (PlayerState state in players.Values)
        {
            if (state.blade == null) continue;
            if (!bladesEnabled || !state.blade.enabled)
            {
                state.pendingBegin = false;
                state.pendingUpdate = false;
                state.pendingEnd = false;
                continue;
            }

            if (state.pendingBegin)
            {
                state.blade.BeginNormalizedSlice(state.cursor);
                state.pendingBegin = false;
            }

            if (state.pendingUpdate)
            {
                if (!state.blade.slicing)
                {
                    state.blade.BeginNormalizedSlice(state.cursor);
                }
                state.blade.UpdateNormalizedSlice(state.cursor);
                state.pendingUpdate = false;
            }

            if (state.pendingEnd)
            {
                state.blade.EndNormalizedSlice();
                state.pendingEnd = false;
            }
        }

        CleanupTimedOutPlayers();
    }

    private static ReadOnlySpan<char> NextToken(ref ReadOnlySpan<char> remaining)
    {
        int comma = remaining.IndexOf(',');
        if (comma < 0)
        {
            ReadOnlySpan<char> token = remaining;
            remaining = ReadOnlySpan<char>.Empty;
            return token;
        }
        ReadOnlySpan<char> head = remaining.Slice(0, comma);
        remaining = remaining.Slice(comma + 1);
        return head;
    }

    private void ProcessPacket(string packet)
    {
        if (string.IsNullOrEmpty(packet)) return;
        ReadOnlySpan<char> span = packet.AsSpan().Trim();
        ReadOnlySpan<char> cmdSpan = NextToken(ref span);
        ReadOnlySpan<char> idSpan = NextToken(ref span);
        if (idSpan.IsEmpty) return;

        string playerId = idSpan.ToString();
        PlayerState state = GetOrCreatePlayer(playerId);
        if (state == null) return;

        state.lastSeenTime = Time.unscaledTime;
        bool canDriveBlade = bladesEnabled && state.blade != null && state.blade.enabled;

        if (cmdSpan.Equals("point", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> xSpan = NextToken(ref span);
            ReadOnlySpan<char> ySpan = NextToken(ref span);
            if (TryParseFloat(xSpan, out float px) && TryParseFloat(ySpan, out float py))
            {
                state.cursor = new Vector2(Mathf.Clamp01(px), Mathf.Clamp01(py));
                state.pendingEnd = false;
                state.pendingUpdate = canDriveBlade;
            }
            return;
        }

        if (cmdSpan.Equals("touch_move", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> xSpan = NextToken(ref span);
            ReadOnlySpan<char> ySpan = NextToken(ref span);
            if (TryParseFloat(xSpan, out float mx) && TryParseFloat(ySpan, out float my))
            {
                state.cursor = new Vector2(Mathf.Clamp01(mx), Mathf.Clamp01(my));
                state.pendingEnd = false;
                state.pendingUpdate = canDriveBlade;
            }
            return;
        }

        if (cmdSpan.Equals("gyro", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> yawSpan = NextToken(ref span);
            ReadOnlySpan<char> pitchSpan = NextToken(ref span);
            if (TryParseFloat(yawSpan, out float yawRate) && TryParseFloat(pitchSpan, out float pitchRate))
            {
                if (Mathf.Abs(yawRate) < gyroDeadzone) yawRate = 0f;
                if (Mathf.Abs(pitchRate) < gyroDeadzone) pitchRate = 0f;

                float speed = Mathf.Sqrt(yawRate * yawRate + pitchRate * pitchRate);
                if (speed >= activeThreshold)
                {
                    float dt = Time.unscaledDeltaTime;
                    state.cursor.x = Mathf.Clamp01(state.cursor.x - yawRate * gyroSensitivity * dt);
                    state.cursor.y = Mathf.Clamp01(state.cursor.y + pitchRate * gyroSensitivity * dt);
                    state.pendingEnd = false;
                    state.pendingUpdate = canDriveBlade;
                    if (speed >= activeThreshold * 3.5f)
                    {
                        state.uiSwipePulse = true;
                    }
                }
                else if (canDriveBlade && state.blade.slicing)
                {
                    state.pendingUpdate = false;
                    state.pendingEnd = true;
                }
            }
            return;
        }

        if (cmdSpan.Equals("ping", StringComparison.Ordinal)) return;

        if (cmdSpan.Equals("touch_start", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> xSpan = NextToken(ref span);
            ReadOnlySpan<char> ySpan = NextToken(ref span);
            if (TryParseFloat(xSpan, out float sx) && TryParseFloat(ySpan, out float sy))
            {
                state.cursor = new Vector2(Mathf.Clamp01(sx), Mathf.Clamp01(sy));
                state.pendingEnd = false;
                state.pendingBegin = canDriveBlade;
                state.uiSwipePulse = true;
            }
            return;
        }

        if (cmdSpan.Equals("end", StringComparison.Ordinal))
        {
            state.pendingUpdate = false;
            state.pendingEnd = canDriveBlade;
            return;
        }

        if (cmdSpan.Equals("recenter", StringComparison.Ordinal))
        {
            state.cursor = new Vector2(0.5f, 0.5f);
            state.pendingUpdate = false;
            state.pendingEnd = canDriveBlade;
            if (canDriveBlade) state.blade.MoveToNormalized(state.cursor);
            return;
        }

        if (cmdSpan.Equals("hello", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> nameSpan = NextToken(ref span);
            if (!nameSpan.IsEmpty)
            {
                string sanitized = SanitizePlayerName(nameSpan.ToString());
                if (!string.IsNullOrEmpty(sanitized)) state.displayName = sanitized;
            }
            if (canDriveBlade) state.blade.MoveToNormalized(state.cursor);
            return;
        }

        if (cmdSpan.Equals("name", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> nameSpan = NextToken(ref span);
            if (!nameSpan.IsEmpty)
            {
                string sanitized = SanitizePlayerName(nameSpan.ToString());
                if (!string.IsNullOrEmpty(sanitized)) state.displayName = sanitized;
            }
            return;
        }

        if (cmdSpan.Equals("disconnect", StringComparison.Ordinal))
        {
            DisconnectPlayer(playerId);
        }
    }

    private void DisconnectPlayer(string playerId)
    {
        if (players.TryGetValue(playerId, out PlayerState st))
        {
            if (st.blade != null)
            {
                Destroy(st.blade.gameObject);
            }
            players.Remove(playerId);
            GameManager.Instance?.RemovePlayer(playerId);
            Debug.Log($"[PlayerBladeManager] Player disconnected: {playerId}");
        }
    }

    private static string SanitizePlayerName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;
        string clean = rawName.Replace(",", "").Replace("<", "").Replace(">", "").Trim();
        if (clean.Length > 14) clean = clean.Substring(0, 14).Trim();
        return clean.ToUpperInvariant();
    }

    private PlayerState GetOrCreatePlayer(string playerId)
    {
        if (players.TryGetValue(playerId, out PlayerState existing))
        {
            return existing;
        }

        if (bladeTemplate == null)
        {
            Debug.LogWarning("PlayerBladeManager: No bladeTemplate found in scene.");
            return null;
        }

        Blade instance = Instantiate(bladeTemplate);
        instance.name = $"Blade_{playerId}";
        instance.useMouseInput = false;
        instance.enabled = bladesEnabled;

        // Ensure cloned scene template does not duplicate PlayerBladeManager
        PlayerBladeManager extraManager = instance.GetComponent<PlayerBladeManager>();
        if (extraManager != null)
        {
            Destroy(extraManager);
        }

        Color color = playerColors != null && playerColors.Length > 0
            ? playerColors[nextColorIndex % playerColors.Length]
            : Color.cyan;
        nextColorIndex++;

        instance.InitializePlayer(playerId, color);
        Debug.Log($"[PlayerBladeManager] Player connected: {playerId}");

        PlayerState state = new PlayerState
        {
            blade = instance,
            color = color,
            lastSeenTime = Time.unscaledTime
        };
        players[playerId] = state;
        GameManager.Instance?.RegisterPlayer(playerId);
        return state;
    }

    /// <summary>
    /// Immediately disconnects players who have been inactive beyond <paramref name="maxIdleSeconds"/>.
    /// </summary>
    public int PruneInactivePlayers(float maxIdleSeconds)
    {
        List<string> toRemove = null;
        float now = Time.unscaledTime;

        foreach (var kvp in players)
        {
            if (now - kvp.Value.lastSeenTime > maxIdleSeconds)
            {
                toRemove ??= new List<string>();
                toRemove.Add(kvp.Key);
            }
        }

        if (toRemove == null) return 0;
        for (int i = 0; i < toRemove.Count; i++)
        {
            DisconnectPlayer(toRemove[i]);
        }
        return toRemove.Count;
    }

    private void CleanupTimedOutPlayers()
    {
        List<string> toRemove = null;
        float now = Time.unscaledTime;

        foreach (var kvp in players)
        {
            if (now - kvp.Value.lastSeenTime > playerTimeoutSeconds)
            {
                toRemove ??= new List<string>();
                toRemove.Add(kvp.Key);
            }
        }

        if (toRemove == null) return;
        foreach (string id in toRemove)
        {
            DisconnectPlayer(id);
        }
    }

    private static bool TryParseFloat(ReadOnlySpan<char> s, out float value) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
