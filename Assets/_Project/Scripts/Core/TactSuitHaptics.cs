using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace TactSuitIntegration
{
    [DisallowMultipleComponent]
    public sealed class TactSuitHaptics : MonoBehaviour
    {
        public enum Side { Both, Front, Back, Left, Right }

        public static TactSuitHaptics Instance { get; private set; }
        [SerializeField, Range(0f, 1f)] float strength = 1f;
        [SerializeField, Range(0f, 1f)] float headStrength = 1f;
        BhapticsVest m_Vest;

        public bool IsVestConnected => m_Vest?.VestConnected == true;
        public bool IsHeadConnected => m_Vest?.HeadConnected == true;
        public string Status => m_Vest?.Status ?? "Подключение TactSuit доступно в Windows.";

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnEnable()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (Instance == this)
                m_Vest = new BhapticsVest(Application.identifier, Application.productName);
#endif
        }

        void Update() => m_Vest?.Tick(Time.realtimeSinceStartup);

        void OnDisable()
        {
            m_Vest?.Dispose();
            m_Vest = null;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool PlayPulse(float intensity, float seconds, Side side = Side.Both)
            => m_Vest?.Play(Mathf.Clamp01(intensity) * strength, seconds, side) == true;

        public bool PlayHeadPulse(float intensity, float seconds)
            => m_Vest?.PlayHead(Mathf.Clamp01(intensity) * headStrength, seconds) == true;

        public bool PlayImpact(Vector3 localImpact, float intensity)
        {
            Side side = Side.Both;
            if (localImpact.sqrMagnitude > 0.0001f)
            {
                side = Mathf.Abs(localImpact.x) > Mathf.Abs(localImpact.z)
                    ? (localImpact.x < 0f ? Side.Left : Side.Right)
                    : (localImpact.z < 0f ? Side.Back : Side.Front);
            }
            return PlayPulse(intensity, 0.28f, side);
        }

        public void StopGameplay() => m_Vest?.StopGameplay();

        [ContextMenu("Проверить жилет")]
        public void TestVest()
        {
            if (!Application.isPlaying)
                return;
            bool queued = m_Vest?.Play(strength * 0.7f, 0.35f, Side.Both, true) == true;
            Debug.Log(queued ? "[TactSuit] Пробный импульс жилета поставлен в очередь." :
                strength <= 0f ? "[TactSuit] Увеличьте Strength." : "[TactSuit] " + Status);
        }

        [ContextMenu("Проверить TactVisor")]
        public void TestVisor()
        {
            if (!Application.isPlaying)
                return;
            bool queued = m_Vest?.PlayHead(headStrength, 0.4f, true) == true;
            Debug.Log(queued ? $"[TactSuit] Пробный импульс TactVisor отправлен (позиция: {m_Vest.HeadPositionName})." :
                headStrength <= 0f ? "[TactSuit] Увеличьте Head Strength." : "[TactSuit] " + Status);
        }
    }

    internal sealed class BhapticsVest : IDisposable
    {
        readonly Uri m_PlayerUri;
        const string Front = "VestFront", Back = "VestBack", DefaultHead = "Head", GameplayPrefix = "Unity.Game.";
        const int MaxQueued = 24;
        readonly List<Command> m_Pending = new List<Command>();
        readonly HashSet<string> m_GameplayKeys = new HashSet<string>();
        ClientWebSocket m_Socket;
        CancellationTokenSource m_Connection;
        Task m_Connect, m_Send;
        Task<string> m_Receive;
        float m_RetryAt;
        bool m_VestPresent;
        bool m_HeadPresent;
        string m_HeadPosition = DefaultHead;
        string m_LastPositionsLog;

        bool SocketOpen => m_Socket?.State == WebSocketState.Open;
        public bool VestConnected => SocketOpen && m_VestPresent;
        public bool HeadConnected => SocketOpen && m_HeadPresent;
        public string HeadPositionName => m_HeadPosition;

        public string Status
        {
            get
            {
                if (!SocketOpen)
                    return "Нет связи с bHaptics Player. Откройте Player на этом ПК.";
                if (m_VestPresent && m_HeadPresent) return $"Жилет и TactVisor ({m_HeadPosition}) подключены.";
                if (m_VestPresent) return "Жилет подключён. TactVisor не найден в ConnectedPositions (отправка всё равно идёт на Head).";
                if (m_HeadPresent) return $"TactVisor ({m_HeadPosition}) подключён. Жилет не найден в Player.";
                return "Player отвечает. Подключите жилет и TactVisor в разделе Device.";
            }
        }

        public void Tick(float now)
        {
            if (m_Socket == null)
            {
                if (now < m_RetryAt)
                    return;
                m_RetryAt = now + 2f;
                m_Socket = new ClientWebSocket();
                m_Connection = new CancellationTokenSource(1500);
                m_Connect = m_Socket.ConnectAsync(m_PlayerUri, m_Connection.Token);
                return;
            }

            if (m_Connect != null)
            {
                if (!m_Connect.IsCompleted)
                    return;
                if (Failed(m_Connect))
                {
                    Dispose();
                    return;
                }
                m_Connect = null;
                m_Connection.Dispose();
                m_Connection = new CancellationTokenSource();
            }

            if (!SocketOpen || Failed(m_Send) || Failed(m_Receive))
            {
                Dispose();
                return;
            }

            if (m_Receive?.IsCompleted == true)
            {
                string message = m_Receive.Result;
                if (message == null)
                {
                    Dispose();
                    return;
                }
                var status = JsonUtility.FromJson<PlayerStatus>(message);
                if (status?.ConnectedPositions != null)
                {
                    string joined = string.Join(", ", status.ConnectedPositions);
                    if (joined != m_LastPositionsLog)
                    {
                        m_LastPositionsLog = joined;
                        Debug.Log($"[TactSuit] ConnectedPositions от Player: [{joined}]");
                    }

                    bool vestPresent = Array.Exists(status.ConnectedPositions,
                        v => !string.IsNullOrEmpty(v) && (v == "Vest" || v == Front || v == Back));
                    if (vestPresent != m_VestPresent)
                        Debug.Log(vestPresent ? "[TactSuit] жилет подключён" : "[TactSuit] жилет отключён");
                    m_VestPresent = vestPresent;

                    string foundHead = Array.Find(status.ConnectedPositions, IsHeadPosition);
                    bool headPresent = !string.IsNullOrEmpty(foundHead);
                    if (headPresent)
                        m_HeadPosition = foundHead;
                    if (headPresent != m_HeadPresent)
                        Debug.Log(headPresent ? $"[TactSuit] TactVisor подключён ({m_HeadPosition})" : "[TactSuit] TactVisor отключён");
                    m_HeadPresent = headPresent;
                }
                m_Receive = null;
            }
            m_Receive ??= ReceiveStatus(m_Socket, m_Connection.Token);

            if (m_Pending.Count == 0 || m_Send?.IsCompleted == false)
                return;
            if (SocketOpen)
            {
                string json = BuildRequest();
                m_Send = m_Socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json)),
                    WebSocketMessageType.Text, true, m_Connection.Token);
            }
            m_Pending.Clear();
        }

        static bool IsHeadPosition(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("tactal", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("visor", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("face", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        string BuildRequest()
        {
            var json = new StringBuilder("{\"Register\":[],\"Submit\":[");
            for (int i = 0; i < m_Pending.Count; i++)
            {
                if (i > 0) json.Append(',');
                var command = m_Pending[i];
                json.Append(command.Frame == null
                    ? JsonUtility.ToJson(new StopCommand { type = command.type, key = command.key })
                    : JsonUtility.ToJson(command));
            }
            return json.Append("]}").ToString();
        }

        public BhapticsVest(string appId, string appName)
        {
            m_PlayerUri = new Uri("ws://127.0.0.1:15881/v2/feedbacks?app_id=" +
                Uri.EscapeDataString(appId) + "&app_name=" + Uri.EscapeDataString(appName));
        }

        public bool Play(float strength, float seconds, TactSuitHaptics.Side side, bool test = false)
        {
            int intensity = Mathf.RoundToInt(55f * strength);
            if (!VestConnected || intensity < 1 || seconds <= 0f || m_Pending.Count > MaxQueued - 2)
                return false;

            int duration = Mathf.Clamp(Mathf.RoundToInt(seconds * 1000f), 100, 450);
            string key = test ? "Unity.Test." : GameplayPrefix;
            float x = side == TactSuitHaptics.Side.Left ? 0.18f : side == TactSuitHaptics.Side.Right ? 0.82f : 0.5f;
            if (side != TactSuitHaptics.Side.Back)
                AddFrame(key, Front, x, intensity, duration, !test);
            if (side != TactSuitHaptics.Side.Front)
                AddFrame(key, Back, 1f - x, intensity, duration, !test);
            return true;
        }

        public bool PlayHead(float strength, float seconds, bool test = false)
        {
            int intensity = Mathf.Clamp(Mathf.RoundToInt(95f * strength), 0, 100);
            if (!SocketOpen || intensity < 1 || seconds <= 0f || m_Pending.Count > MaxQueued - 1)
                return false;

            int duration = Mathf.Clamp(Mathf.RoundToInt(seconds * 1000f), 120, 450);
            string pos = string.IsNullOrEmpty(m_HeadPosition) ? DefaultHead : m_HeadPosition;
            string key = (test ? "Unity.Test." : GameplayPrefix) + pos;

            m_Pending.Add(new Command
            {
                type = "frame",
                key = key,
                Frame = new Frame
                {
                    position = pos,
                    durationMillis = duration,
                    pathPoints = Array.Empty<PathPoint>(),
                    dotPoints = new[]
                    {
                        new DotPoint { index = 0, intensity = intensity },
                        new DotPoint { index = 1, intensity = intensity },
                        new DotPoint { index = 2, intensity = intensity },
                        new DotPoint { index = 3, intensity = intensity }
                    }
                }
            });
            if (!test)
                m_GameplayKeys.Add(key);
            return true;
        }

        void AddFrame(string key, string position, float x, int intensity, int duration, bool gameplay)
        {
            key += position;
            m_Pending.Add(new Command
            {
                type = "frame",
                key = key,
                Frame = new Frame
                {
                    position = position,
                    durationMillis = duration,
                    pathPoints = new[] { new PathPoint { x = x, y = 0.5f, intensity = intensity, motorCount = 3 } },
                    dotPoints = Array.Empty<DotPoint>()
                }
            });
            if (gameplay)
                m_GameplayKeys.Add(key);
        }

        public void StopGameplay()
        {
            m_Pending.RemoveAll(c => c.key.StartsWith(GameplayPrefix, StringComparison.Ordinal));
            if (SocketOpen)
                foreach (string key in m_GameplayKeys)
                    m_Pending.Add(new Command { type = "turnOff", key = key });
            m_GameplayKeys.Clear();
        }

        public void Dispose()
        {
            m_Connection?.Cancel();
            m_Socket?.Dispose();
            m_Connection?.Dispose();
            m_Connection = null;
            m_Socket = null;
            m_Connect = null;
            m_Send = null;
            m_Receive = null;
            m_VestPresent = false;
            m_HeadPresent = false;
            m_HeadPosition = DefaultHead;
            m_LastPositionsLog = null;
            m_Pending.Clear();
            m_GameplayKeys.Clear();
        }

        static bool Failed(Task task)
        {
            if (task?.IsFaulted == true)
            {
                _ = task.Exception;
                return true;
            }
            return task?.IsCanceled == true;
        }

        static async Task<string> ReceiveStatus(ClientWebSocket socket, CancellationToken token)
        {
            var chunk = new byte[2048];
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(chunk), token).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > 65536)
                    return null;
                message.Write(chunk, 0, result.Count);
            } while (!result.EndOfMessage);
            return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
        }

        [Serializable] sealed class PlayerStatus { public string[] ConnectedPositions = null; }
        [Serializable] struct StopCommand { public string type, key; }
        [Serializable] sealed class Command { public string type, key; public Frame Frame; }
        [Serializable]
        sealed class Frame
        {
            public string position;
            public int durationMillis;
            public PathPoint[] pathPoints;
            public DotPoint[] dotPoints;
        }
        [Serializable] struct PathPoint { public float x, y; public int intensity, motorCount; }
        [Serializable] struct DotPoint { public int index, intensity; }
    }
}