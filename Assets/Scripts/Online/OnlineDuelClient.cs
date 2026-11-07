using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace JujutsuDuel.Online
{
[DefaultExecutionOrder(-20)]
public sealed class OnlineDuelClient : MonoBehaviour
{
        public static string VerifyNativeBridge()
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("Run the bridge smoke check outside Play mode.");
            if (NativeTransport.JD_Version() != 1 || NativeTransport.JD_Init() == 0)
                throw new InvalidOperationException("Native bridge initialization failed.");
            NativeTransport.JD_Shutdown();
            return "GameNetworkingSockets native init/shutdown OK";
        }
    public const string ScenePath = "Assets/Scenes/OnlineDuel.unity";
    public Transform gojo, sukuna;
    public Camera viewCamera;
    public TMP_InputField addressField, portField;
    public TMP_Text statusLabel, playersLabel;
    public Button connectButton, disconnectButton, returnButton;
    public JujutsuDuel.Prototype.PrototypeCamera gojoCamera, sukunaCamera;
    readonly byte[] receiveBuffer = new byte[1024];
    readonly List<MoveInput> pending = new List<MoveInput>();
    readonly OnlineActorState[] actors = new OnlineActorState[2];
    readonly ushort[] energies = new ushort[2];
    readonly byte[] defenses = new byte[2];
    readonly uint[] cleaveSerials = new uint[2];
    readonly uint[] cleaveHitSerials = new uint[2];
    readonly uint[] aoSerials = new uint[2];
    readonly uint[] aoHitSerials = new uint[2];
    OnlineAoVisual aoVisual;
    readonly byte[] aoPhases = new byte[2];
    readonly Vector3[] aoPositions = new Vector3[2];
    readonly float[] aoRemaining = new float[2];
    readonly bool[] present = new bool[2];
    readonly uint[] shownPunches = new uint[2];
    readonly uint[] shownCleaves = new uint[2];
    readonly uint[] shownCleaveHits = new uint[2];
    readonly uint[] shownAo = new uint[2];
    readonly uint[] shownAoHits = new uint[2];
    readonly JujutsuDuel.Prototype.GojoMotionPresenter[] motions = new JujutsuDuel.Prototype.GojoMotionPresenter[2];
    readonly OnlinePresentation presentation = new OnlinePresentation();
    readonly Queue<DelayedSnapshot> delayedSnapshots = new Queue<DelayedSnapshot>();
    struct DelayedSnapshot
    {
        internal byte[] Data;
        internal double ReceivedAt;
    }
    uint connection, nextSequence, resendSequence = 1, lastTick, pingNonce, roundId;
    byte ownId, phase, winner, readyMask;
    bool initialized, welcomed, haveTick, previousRunInBackground, restartRequested, punchQueued, stepQueued, defenseQueued, cleaveQueued, aoQueued;
    double connectedAt, lastPacketAt, nextSendAt, nextPingAt, pingAt;
    float lastAim;
    int queuedAoRangeSteps;
    string connectionStatus = "서버 주소와 포트를 입력한 뒤 접속하세요";
    float rttMs;
    int artificialLatencyMs;
    StreamWriter trace;
    public uint ServerTick => lastTick;
    public byte PlayerId => ownId;
    public bool IsConnected => welcomed;
    public int PendingInputs => pending.Count;
    public float RttMs => rttMs;
    public int ArtificialLatencyMs => artificialLatencyMs;
    public bool InterpolationEnabled => presentation.InterpolationEnabled;
    public bool PredictionEnabled => presentation.PredictionEnabled;
    public float LastCorrectionMeters => presentation.LastCorrectionMeters;
    public int InterpolatedFrames => presentation.InterpolatedFrames;
    public int PredictedFrames => presentation.PredictedFrames;
    public uint RoundId => roundId;
    public byte RoundPhase => phase;
    public byte Winner => winner;
    public OnlineActorState GetActor(int index) => actors[index];
    public ushort GetEnergy(int index) => energies[index];
    public byte GetDefense(int index) => defenses[index];
    public uint GetCleaveSerial(int index) => cleaveSerials[index];
    public uint GetCleaveHitSerial(int index) => cleaveHitSerials[index];
    public uint GetAoSerial(int index) => aoSerials[index];
    public uint GetAoHitSerial(int index) => aoHitSerials[index];
    internal byte GetAoPhase(int index) => aoPhases[index];
    internal Vector3 GetAoPosition(int index) => aoPositions[index];
    internal float GetAoRemaining(int index) => aoRemaining[index];
    public bool HasActor(int index) => present[index];
    public event Action<uint, OnlineActorState[]> SnapshotReceived;
    // Development probe supplies the same intent that keyboard/aim collection uses.
    // It never writes actor positions and is inert in ordinary play.
    internal Func<Vector3> ProbeIntent;
    internal Func<bool> ProbePunch;
    internal Func<bool> ProbeDefense;
    internal Func<bool> ProbeCleave;
    internal Func<bool> ProbeAo;
    internal Func<sbyte> ProbeAoRangeSteps;
    internal Func<byte> ProbeAirFlags;
    internal event Action<MoveInput> InputGenerated;
    static double Now => Time.realtimeSinceStartupAsDouble;
    void Start()
    {
        previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        connectButton.onClick.AddListener(Connect);
        disconnectButton.onClick.AddListener(() => Disconnect("접속을 종료했습니다"));
        returnButton.onClick.AddListener(() =>
                                         {
                                             Disconnect();
                                             SceneManager.LoadScene(JujutsuDuel.Prototype.LocalDuelMenu.SelectionScene);
                                         });
        gojo.gameObject.SetActive(false);
        sukuna.gameObject.SetActive(false);
        motions[0] = gojo.GetComponentInChildren<JujutsuDuel.Prototype.GojoMotionPresenter>(true);
        motions[1] = sukuna.GetComponentInChildren<JujutsuDuel.Prototype.GojoMotionPresenter>(true);
        foreach (string arg in Environment.GetCommandLineArgs())
        {
            if (arg.StartsWith("--online-address=", StringComparison.Ordinal))
                addressField.text = arg.Substring(17);
            if (arg.StartsWith("--online-port=", StringComparison.Ordinal))
                portField.text = arg.Substring(14);
            if (arg.StartsWith("--online-latency=", StringComparison.Ordinal) &&
                int.TryParse(arg.Substring(17), out int latency) && latency >= 0 && latency <= 200)
                artificialLatencyMs = latency;
            if (arg == "--online-no-interpolation")
                presentation.InterpolationEnabled = false;
            if (arg == "--online-no-prediction")
                presentation.PredictionEnabled = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (arg.StartsWith("--online-trace=", StringComparison.Ordinal))
            {
                trace = new StreamWriter(arg.Substring(15));
                trace.WriteLine("tick,id,lastInput,x,y,z,yaw,health,energy,defense,punchSerial,cleaveSerial,cleaveHitSerial");
                trace.AutoFlush = true;
            }
#endif
        }
        if (Array.Exists(Environment.GetCommandLineArgs(), a => a == "--online-connect"))
            Connect();
    }
    static bool PrivateAddress(string text, out string address)
    {
        address = text == "localhost" ? "127.0.0.1" : text;
        if (!IPAddress.TryParse(address, out var ip) ||
            ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var b = ip.GetAddressBytes();
        return b[0] == 127 || b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
    }
    public void Connect()
    {
        if (initialized)
            return;
        if (!PrivateAddress(addressField.text.Trim(), out string address) ||
            !int.TryParse(portField.text, out int port) || port < 1024 || port > 65535)
        {
            connectionStatus = "로컬/LAN IPv4 주소와 1024~65535 포트를 확인하세요";
            return;
        }
        try
        {
            if (IntPtr.Size != 8 || !BitConverter.IsLittleEndian || NativeTransport.JD_Version() != 1 ||
                NativeTransport.JD_Init() == 0)
                throw new InvalidOperationException();
            initialized = true;
            connection = NativeTransport.JD_Connect(address, port);
            if (connection == 0)
            {
                Disconnect("접속을 시작할 수 없습니다");
                return;
            }
            connectedAt = lastPacketAt = Now;
            connectionStatus = "서버에 접속 중...";
        }
        catch (DllNotFoundException)
        {
            Disconnect("JujutsuNet.dll이 없습니다. BuildOnlineServer.ps1을 실행하세요");
        }
        catch (Exception e)
        {
            Debug.LogWarning("Online connect: " + e.GetType().Name);
            Disconnect("네이티브 통신을 초기화하지 못했습니다");
        }
    }
    public void Disconnect(string reason = "Disconnected")
    {
        if (initialized)
        {
            if (connection != 0)
                NativeTransport.JD_Close(connection);
            NativeTransport.JD_Shutdown();
        }
        initialized = welcomed = haveTick = false;
        connection = 0;
        ownId = 0;
        nextSequence = lastTick = roundId = 0;
        phase = winner = readyMask = 0;
        restartRequested = punchQueued = stepQueued = defenseQueued = cleaveQueued = aoQueued = false;
        queuedAoRangeSteps = 0;
        if (gojoCamera != null) gojoCamera.SuppressZoom = false;
        resendSequence = 1;
        pending.Clear();
        Array.Clear(shownPunches, 0, shownPunches.Length);
        delayedSnapshots.Clear();
        presentation.Reset();
        Array.Clear(present, 0, present.Length);
        Array.Clear(energies, 0, energies.Length);
        Array.Clear(defenses, 0, defenses.Length);
        Array.Clear(cleaveSerials, 0, cleaveSerials.Length);
        Array.Clear(cleaveHitSerials, 0, cleaveHitSerials.Length);
        Array.Clear(aoSerials, 0, aoSerials.Length);
        Array.Clear(aoHitSerials, 0, aoHitSerials.Length);
        Array.Clear(aoPhases, 0, aoPhases.Length);
        Array.Clear(aoPositions, 0, aoPositions.Length);
        Array.Clear(aoRemaining, 0, aoRemaining.Length);
        Array.Clear(shownAo, 0, shownAo.Length);
        Array.Clear(shownAoHits, 0, shownAoHits.Length);
        if (aoVisual != null) aoVisual.Clear();
        Array.Clear(shownCleaves, 0, shownCleaves.Length);
        Array.Clear(shownCleaveHits, 0, shownCleaveHits.Length);
        if (gojo != null)
            gojo.gameObject.SetActive(false);
        if (sukuna != null)
            sukuna.gameObject.SetActive(false);
        connectionStatus = reason;
    }
    void Update()
    {
        if (Application.isFocused)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.f6Key.wasPressedThisFrame)
                    presentation.InterpolationEnabled = !presentation.InterpolationEnabled;
                if (keyboard.f7Key.wasPressedThisFrame)
                    presentation.PredictionEnabled = !presentation.PredictionEnabled;
                if (keyboard.f8Key.wasPressedThisFrame)
                    artificialLatencyMs = (artificialLatencyMs + 100) % 300;
                if (welcomed && phase == 1 && ownId == 2 && keyboard.spaceKey.wasPressedThisFrame)
                    stepQueued = true;
                if (welcomed && phase == 1 && keyboard.cKey.wasPressedThisFrame)
                    defenseQueued = true;
                if (welcomed && phase == 1 && ownId == 2 && keyboard.eKey.wasPressedThisFrame)
                    cleaveQueued = true;
                if (welcomed && phase == 1 && ownId == 1 && keyboard.qKey.wasPressedThisFrame)
                    aoQueued = true;
                if (welcomed && phase == 2 && !restartRequested && keyboard.rKey.wasPressedThisFrame)
                    RequestRestart();
            }
            UpdateAoZoomSuppression();
            CaptureAoRangeScroll();
            if (welcomed && phase == 1 && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                punchQueued = true;
        }
        if (initialized)
        {
            try
            {
                Pump();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Online receive: " + e.GetType().Name);
                Disconnect("수신 데이터가 올바르지 않습니다");
            }
        }
        if (welcomed)
            presentation.Render(ownId, actors, present, gojo, sukuna, Now);
        connectButton.interactable = !initialized;
        disconnectButton.interactable = initialized;
        addressField.interactable = portField.interactable = !initialized;
        statusLabel.text =
            welcomed ? $"온라인 / P{ownId} {(ownId==1?"고죠":"스쿠나")} / RTT {rttMs:F0}ms / {RoundStatus()}"
                     : connectionStatus;
        if (welcomed && ownId == 1 && aoPhases[0] == 1)
            statusLabel.text += $" | Ao {aoRemaining[0]:F0}m (Shift+wheel)";
        playersLabel.text =
            $"P1 고죠: {(present[0]?Position(0):"접속 대기")}\nP2 스쿠나: {(present[1]?Position(1):"접속 대기")}\nF6 상대 보간 {(presentation.InterpolationEnabled?"ON":"OFF")} · F7 내 예측 {(presentation.PredictionEnabled?"ON":"OFF")}\nF8 수신 지연 {artificialLatencyMs}ms · 보정 {presentation.LastCorrectionMeters:F3}m\nWASD 이동 · Space 상승/발판 · Alt 하강 · C 방어 · P1 Q 아오 생성/발사 · P2 E 팔 · 왼쪽 클릭 펀치 · 결과 뒤 양쪽 R";
    }
    string RoundStatus() => phase == 0 ? "상대 접속 대기" : phase == 1 ? $"대전 중 / tick {lastTick}" :
        $"{(winner==0?"무승부":winner==ownId?"승리":"패배")} / 재시작 준비 {((readyMask&1)!=0?1:0)+((readyMask&2)!=0?1:0)}/2";
    string Position(int index)
    {
        var state = actors[index];
        return $"HP {state.Health}/100 · 주력 {energies[index]}/1000 · {(defenses[index] == 0?"방어 꺼짐":index == 0?"무하한":"영역전연")} · ({state.X:F1}, {state.Y:F1}, {state.Z:F1})";
    }
    internal void RequestRestart()
    {
        if (NativeTransport.Send(connection, OnlineProtocol.Write(MessageType.RestartReady, w => w.Write(roundId)), true))
            restartRequested = true;
    }
    void BeginRound(uint nextRound)
    {
        roundId = nextRound;
        phase = 1;
        winner = readyMask = 0;
        restartRequested = haveTick = punchQueued = stepQueued = defenseQueued = cleaveQueued = aoQueued = false;
        nextSequence = lastTick = 0;
        queuedAoRangeSteps = 0;
        if (gojoCamera != null) gojoCamera.SuppressZoom = false;
        resendSequence = 1;
        pending.Clear();
        delayedSnapshots.Clear();
        presentation.Reset();
        Array.Clear(present, 0, present.Length);
        Array.Clear(energies, 0, energies.Length);
        Array.Clear(defenses, 0, defenses.Length);
        Array.Clear(cleaveSerials, 0, cleaveSerials.Length);
        Array.Clear(cleaveHitSerials, 0, cleaveHitSerials.Length);
        Array.Clear(aoSerials, 0, aoSerials.Length);
        Array.Clear(aoHitSerials, 0, aoHitSerials.Length);
        Array.Clear(aoPhases, 0, aoPhases.Length);
        Array.Clear(aoPositions, 0, aoPositions.Length);
        Array.Clear(aoRemaining, 0, aoRemaining.Length);
        Array.Clear(shownAo, 0, shownAo.Length);
        Array.Clear(shownAoHits, 0, shownAoHits.Length);
        if (aoVisual != null) aoVisual.Clear();
        Array.Clear(shownCleaves, 0, shownCleaves.Length);
        Array.Clear(shownCleaveHits, 0, shownCleaveHits.Length);
        gojo.gameObject.SetActive(false);
        sukuna.gameObject.SetActive(false);
        Array.Clear(shownPunches, 0, shownPunches.Length);
        nextSendAt = Now;
    }
    void Pump()
    {
        NativeTransport.JD_Poll();
        DeliverDelayedSnapshots();
        while (NativeTransport.JD_NextEvent(out uint handle, out int state) != 0)
        {
            if (handle != connection)
                continue;
            if (state == 1)
            {
                NativeTransport.Send(connection, OnlineProtocol.Write(MessageType.Hello), true);
            }
            else
            {
                Disconnect("서버와 연결이 종료됐습니다");
                return;
            }
        }
        for (int n = 0; n < 64 && initialized; ++n)
        {
            int size = NativeTransport.JD_Receive(out uint handle, receiveBuffer, receiveBuffer.Length);
            if (size == 0)
                break;
            if (size < 0)
                throw new InvalidDataException();
            if (handle != connection)
                continue;
            lastPacketAt = Now;
            if (welcomed && size >= 8 && receiveBuffer[6] == (byte)MessageType.Snapshot && artificialLatencyMs > 0)
            {
                if (delayedSnapshots.Count >= 64)
                    throw new InvalidDataException("Delayed snapshot queue full");
                var data = new byte[size];
                Buffer.BlockCopy(receiveBuffer, 0, data, 0, size);
                delayedSnapshots.Enqueue(new DelayedSnapshot { Data = data, ReceivedAt = Now });
            }
            else
                ReceivePacket(receiveBuffer, size);
        }
        DeliverDelayedSnapshots();
        if (!initialized)
            return;
        if ((!welcomed && Now - connectedAt > 6) || (welcomed && Now - lastPacketAt > 5))
        {
            Disconnect("서버 응답이 없습니다");
            return;
        }
        if (!welcomed)
            return;
        if (phase == 1 && Now >= nextSendAt)
        {
            // Command sampling is 60 Hz independently of screen FPS. Bound
            // catch-up to four commands so a stall never becomes a packet flood.
            Vector3 intent = ReadIntent();
            bool punch = ReadPunch();
            byte airFlags = ReadAirFlags();
            byte defenseFlags = ReadDefenseFlags();
            byte cleaveFlags = ReadCleaveFlags();
            byte aoFlags = ReadAoFlags();
            sbyte rangeSteps = ReadAoRangeSteps();
            int samples = 0;
            while (Now >= nextSendAt && samples++ < 4)
            {
                if (pending.Count >= 120 || nextSequence >= 0xffff0000)
                {
                    Disconnect("입력 확인이 지연됩니다. 다시 접속하세요");
                    return;
                }
                var input = new MoveInput { Sequence = ++nextSequence, X = intent.x, Z = intent.y, Yaw = intent.z,
                                            Flags = (byte)((punch && cleaveFlags == 0 && aoFlags == 0 && samples == 1 ? MoveInput.Punch : 0) |
                                                           (samples == 1 ? (airFlags | defenseFlags | cleaveFlags | aoFlags) : (airFlags & ~MoveInput.Step))),
                                            RangeSteps = samples == 1 ? rangeSteps : (sbyte)0 };
                pending.Add(input);
                presentation.Predict(input);
                InputGenerated?.Invoke(input);
                nextSendAt += OnlineRules.Step;
            }
            if (Now - nextSendAt > OnlineRules.Step * 4)
                nextSendAt = Now;
            int first = pending.FindIndex(p => p.Sequence >= resendSequence);
            if (first < 0)
                first = 0;
            int countToSend = Math.Min(OnlineProtocol.MaxBatch, pending.Count - first);
            resendSequence = pending[first + countToSend - 1].Sequence + 1;
            byte[] data = OnlineProtocol.Write(MessageType.Inputs, w =>
                                                                   {
                                                                        w.Write(roundId);
                                                                        w.Write((byte)countToSend);
                                                                        for (int i = first; i < first + countToSend; ++i)
                                                                       {
                                                                           var p = pending[i];
                                                                           w.Write(p.Sequence);
                                                                           w.Write(p.X);
                                                                           w.Write(p.Z);
                                                                           w.Write(p.Yaw);
                                                                           w.Write(p.Flags);
                                                                           w.Write(p.RangeSteps);
                                                                       }
                                                                   });
            NativeTransport.Send(connection, data);
        }
        if (Now >= nextPingAt)
        {
            nextPingAt = Now + 1;
            pingAt = Now;
            var data = OnlineProtocol.Write(MessageType.Ping, w => w.Write(++pingNonce));
            NativeTransport.Send(connection, data);
        }
    }
    void ReceivePacket(byte[] data, int size)
    {
        using (var stream = new MemoryStream(data, 0, size)) using (var reader = new BinaryReader(stream))
            Receive(reader);
    }
    void DeliverDelayedSnapshots()
    {
        while (initialized && delayedSnapshots.Count > 0 &&
               Now - delayedSnapshots.Peek().ReceivedAt >= artificialLatencyMs / 1000.0)
        {
            var packet = delayedSnapshots.Dequeue();
            ReceivePacket(packet.Data, packet.Data.Length);
        }
    }
    Vector3 ReadIntent()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeIntent != null)
            return ProbeIntent();
#endif
        if (!Application.isFocused)
            return new Vector3(0, 0, lastAim);
        var keyboard = Keyboard.current;
        Vector2 keys = Vector2.zero;
        if (keyboard != null)
        {
            keys.x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            keys.y = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            keys = Vector2.ClampMagnitude(keys, 1);
        }
        Vector3 forward = Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up).normalized;
        Vector3 movement = Vector3.Cross(Vector3.up, forward) * keys.x + forward * keys.y;
        var mouse = Mouse.current;
        if (mouse != null && viewCamera.pixelRect.Contains(mouse.position.ReadValue()))
        {
            var plane = new Plane(Vector3.up, Vector3.zero);
            var ray = viewCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (plane.Raycast(ray, out float distance))
            {
                var root = ownId == 1 ? gojo : sukuna;
                var direction = ray.GetPoint(distance) - root.position;
                if (direction.sqrMagnitude > .001f)
                    lastAim = OnlineRules.Wrap(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            }
        }
        return new Vector3(movement.x, movement.z, lastAim);
    }
    bool ReadPunch()
    {
        bool queued = punchQueued;
        punchQueued = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbePunch != null)
            return queued | ProbePunch();
#endif
        return queued;
    }
    byte ReadAirFlags()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeAirFlags != null)
            return ProbeAirFlags();
#endif
        if (!Application.isFocused || Keyboard.current == null)
            return 0;
        var keyboard = Keyboard.current;
        byte flags = 0;
        if (ownId == 1 && keyboard.spaceKey.isPressed)
            flags |= MoveInput.Ascend;
        if (ownId == 2 && stepQueued)
            flags |= MoveInput.Step;
        stepQueued = false;
        if (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed)
            flags |= MoveInput.Descend;
        return flags;
    }
    byte ReadDefenseFlags()
    {
        bool queued = defenseQueued;
        defenseQueued = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeDefense != null)
            return (queued | ProbeDefense()) ? MoveInput.Defense : (byte)0;
#endif
        return queued ? MoveInput.Defense : (byte)0;
    }
    byte ReadCleaveFlags()
    {
        bool queued = cleaveQueued;
        cleaveQueued = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeCleave != null)
            return (queued | ProbeCleave()) ? MoveInput.Cleave : (byte)0;
#endif
        return queued ? MoveInput.Cleave : (byte)0;
    }
    byte ReadAoFlags()
    {
        bool queued = aoQueued;
        aoQueued = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeAo != null)
            return (queued | ProbeAo()) ? MoveInput.Ao : (byte)0;
#endif
        return queued ? MoveInput.Ao : (byte)0;
    }
    void UpdateAoZoomSuppression()
    {
        if (gojoCamera == null)
            return;
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        gojoCamera.SuppressZoom = welcomed && phase == 1 && ownId == 1 &&
            aoPhases[0] == 1 && Application.isFocused && viewCamera != null &&
            keyboard != null && mouse != null &&
            (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) &&
            viewCamera.pixelRect.Contains(mouse.position.ReadValue()) &&
            (UnityEngine.EventSystems.EventSystem.current == null ||
             !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());
    }
    void CaptureAoRangeScroll()
    {
        if (!welcomed || phase != 1 || ownId != 1 || aoPhases[0] != 1 ||
            viewCamera == null || !Application.isFocused)
            return;
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        if (keyboard == null || mouse == null ||
            !(keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) ||
            !viewCamera.pixelRect.Contains(mouse.position.ReadValue()) ||
            (UnityEngine.EventSystems.EventSystem.current != null &&
             UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()))
            return;
        float scroll = mouse.scroll.ReadValue().y;
        if (!OnlineRules.Finite(scroll) || scroll == 0f)
            return;
        float normalized = Mathf.Abs(scroll) > 10f ? scroll / 120f : scroll;
        int steps = Mathf.Clamp(Mathf.RoundToInt(normalized), -3, 3);
        queuedAoRangeSteps = Mathf.Clamp(queuedAoRangeSteps + steps, -3, 3);
    }

    sbyte ReadAoRangeSteps()
    {
        int steps = queuedAoRangeSteps;
        queuedAoRangeSteps = 0;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (ProbeAoRangeSteps != null)
            steps = Mathf.Clamp(steps + ProbeAoRangeSteps(), -3, 3);
#endif
        return (sbyte)(ownId == 1 && aoPhases[0] == 1 ? steps : 0);
    }
    void Receive(BinaryReader r)
    {
        var type = OnlineProtocol.Header(r);
        // An unreliable snapshot can arrive before the reliable welcome.
        // Only the welcome establishes this client's assigned player ID.
        if (!welcomed && type == MessageType.Snapshot)
            return;
        if (type == MessageType.Welcome)
        {
            byte id = r.ReadByte();
            uint tick = r.ReadUInt32(), rate = r.ReadUInt32(), snap = r.ReadUInt32();
            float speed = r.ReadSingle(), limit = r.ReadSingle();
            uint welcomeRound = r.ReadUInt32();
            byte welcomePhase = r.ReadByte(), welcomeWinner = r.ReadByte();
            OnlineProtocol.End(r);
            if (welcomed || id < 1 || id > 2 || rate != OnlineRules.TickRate || snap != OnlineRules.SnapshotRate ||
                Math.Abs(speed - OnlineRules.Speed) > .0001f || Math.Abs(limit - OnlineRules.Limit) > .0001f ||
                welcomePhase > 2 || welcomeWinner > 2)
                throw new InvalidDataException();
            ownId = id;
            welcomed = true;
            roundId = welcomeRound;
            phase = welcomePhase;
            winner = welcomeWinner;
            lastAim = id == 1 ? 90 : -90;
            nextSendAt = nextPingAt = Now;
            gojoCamera.gameObject.SetActive(id == 1);
            sukunaCamera.gameObject.SetActive(id == 2);
            viewCamera = (id == 1 ? gojoCamera : sukunaCamera).GetComponent<Camera>();
            Debug.Log($"ONLINE_WELCOME id={ownId} tick={tick}");
        }
        else if (type == MessageType.Pong && welcomed)
        {
            uint nonce = r.ReadUInt32();
            OnlineProtocol.End(r);
            if (nonce == pingNonce)
                rttMs = (float)((Now - pingAt) * 1000);
        }
        else if (type == MessageType.RoundState && welcomed)
        {
            uint eventRound = r.ReadUInt32();
            byte eventPhase = r.ReadByte(), eventWinner = r.ReadByte(), eventReady = r.ReadByte();
            byte healthOne = r.ReadByte(), healthTwo = r.ReadByte();
            OnlineProtocol.End(r);
            if (eventPhase > 2 || eventWinner > 2 || eventReady > 3 || healthOne > 100 || healthTwo > 100)
                throw new InvalidDataException();
            if (eventRound < roundId)
                return;
            if (eventRound == roundId && eventPhase < phase)
                return;
            if (eventRound > roundId)
            {
                if (eventPhase != 1)
                    throw new InvalidDataException();
                BeginRound(eventRound);
            }
            phase = eventPhase;
            winner = eventWinner;
            readyMask = eventReady;
            if (phase != 1)
                pending.Clear();
            actors[0].Health = healthOne;
            actors[1].Health = healthTwo;
            Debug.Log($"ONLINE_ROUND round={roundId} phase={phase} winner={winner} ready={readyMask}");
        }
        else if (type == MessageType.Snapshot && welcomed)
        {
            uint tick = r.ReadUInt32();
            uint snapshotRound = r.ReadUInt32();
            byte snapshotPhase = r.ReadByte(), snapshotWinner = r.ReadByte(), snapshotReady = r.ReadByte();
            int count = r.ReadByte();
            if (count < 0 || count > 2 || snapshotPhase > 2 || snapshotWinner > 2 || snapshotReady > 3)
                throw new InvalidDataException();
            var snapshot = new OnlineActorState[count];
            var snapshotEnergy = new ushort[count];
            var snapshotDefense = new byte[count];
            var snapshotCleave = new uint[count];
            var snapshotCleaveHit = new uint[count];
            var snapshotAo = new uint[count];
            var snapshotAoHit = new uint[count];
            var snapshotAoPhase = new byte[count];
            var snapshotAoPosition = new Vector3[count];
            var snapshotAoRemaining = new float[count];
            int mask = 0;
            for (int i = 0; i < count; ++i)
            {
                var a = new OnlineActorState { Id = r.ReadByte(), LastInput = r.ReadUInt32(),
                                               X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(),
                                               Yaw = r.ReadSingle(), Vx = r.ReadSingle(), Vy = r.ReadSingle(),
                                               Vz = r.ReadSingle(), StepHeight = r.ReadSingle(), StepTicks = r.ReadByte(),
                                               Health = r.ReadByte() };
                ushort energy = r.ReadUInt16();
                byte defense = r.ReadByte();
                a.PunchSerial = r.ReadUInt32();
                uint cleaveSerial = r.ReadUInt32();
                uint cleaveHitSerial = r.ReadUInt32();
                uint aoSerial = r.ReadUInt32();
                uint aoHitSerial = r.ReadUInt32();
                byte aoPhase = r.ReadByte();
                Vector3 aoPosition = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float aoRemaining = r.ReadSingle();
                if (a.Id < 1 || a.Id > 2 || (mask & (1 << a.Id)) != 0 || !OnlineRules.Finite(a.X) ||
                    !OnlineRules.Finite(a.Y) || !OnlineRules.Finite(a.Z) || !OnlineRules.Finite(a.Yaw) ||
                    !OnlineRules.Finite(a.Vx) || !OnlineRules.Finite(a.Vy) || !OnlineRules.Finite(a.Vz) ||
                    !OnlineRules.Finite(a.StepHeight) || Math.Abs(a.X) > OnlineRules.Limit + .001f ||
                    a.Y < 0 || a.Y > OnlineRules.AirCeiling + .001f ||
                    Math.Abs(a.Z) > OnlineRules.Limit + .001f || a.StepHeight < 0 ||
                    a.StepHeight > OnlineRules.AirCeiling + .001f || a.StepTicks > OnlineRules.AirStepTicks ||
                    a.Health > 100 || energy > 1000 ||
                    (a.Id == 1 ? defense > 1 || cleaveSerial != 0 || cleaveHitSerial != 0 || aoHitSerial > aoSerial
                               : defense != 0 && defense != 2 || aoSerial != 0 || aoHitSerial != 0) || cleaveHitSerial > cleaveSerial ||
                    aoPhase > 3 || !OnlineRules.Finite(aoPosition.x) ||
                    !OnlineRules.Finite(aoPosition.y) || !OnlineRules.Finite(aoPosition.z) ||
                    !OnlineRules.Finite(aoRemaining) || aoRemaining < 0f || aoRemaining > 20.01f ||
                    (a.Id == 2 && (aoPhase != 0 || aoRemaining != 0f)))
                    throw new InvalidDataException();
                mask |= 1 << a.Id;
                snapshot[i] = a;
                snapshotEnergy[i] = energy;
                snapshotDefense[i] = defense;
                snapshotCleave[i] = cleaveSerial;
                snapshotCleaveHit[i] = cleaveHitSerial;
                snapshotAo[i] = aoSerial;
                snapshotAoHit[i] = aoHitSerial;
                snapshotAoPhase[i] = aoPhase;
                snapshotAoPosition[i] = aoPosition;
                snapshotAoRemaining[i] = aoRemaining;
            }
            OnlineProtocol.End(r);
            if (snapshotRound != roundId)
                return; // Reliable round transition establishes the input epoch first.
            if (phase == 2 && snapshotPhase != 2)
                return; // A delayed fighting snapshot cannot undo a reliable result.
            if (haveTick && tick <= lastTick)
                return;
            haveTick = true;
            lastTick = tick;
            phase = snapshotPhase;
            winner = snapshotWinner;
            readyMask = snapshotReady;
            if (phase != 1)
                pending.Clear();
            Array.Clear(present, 0, 2);
            for (int snapshotIndex = 0; snapshotIndex < snapshot.Length; ++snapshotIndex)
            {
                var a = snapshot[snapshotIndex];
                if (a.Id == ownId)
                {
                    if (a.LastInput > nextSequence)
                        throw new InvalidDataException();
                    pending.RemoveAll(p => p.Sequence <= a.LastInput);
                    presentation.Reconcile(a, pending);
                }
                actors[a.Id - 1] = a;
                energies[a.Id - 1] = snapshotEnergy[snapshotIndex];
                defenses[a.Id - 1] = snapshotDefense[snapshotIndex];
                cleaveSerials[a.Id - 1] = snapshotCleave[snapshotIndex];
                cleaveHitSerials[a.Id - 1] = snapshotCleaveHit[snapshotIndex];
                aoSerials[a.Id - 1] = snapshotAo[snapshotIndex];
                aoHitSerials[a.Id - 1] = snapshotAoHit[snapshotIndex];
                aoPhases[a.Id - 1] = snapshotAoPhase[snapshotIndex];
                aoPositions[a.Id - 1] = snapshotAoPosition[snapshotIndex];
                aoRemaining[a.Id - 1] = snapshotAoRemaining[snapshotIndex];
                present[a.Id - 1] = true;
                Transform root = a.Id == 1 ? gojo : sukuna;
                root.gameObject.SetActive(true);
                if (a.Id != ownId)
                    presentation.AddRemote(a, Now);
                int index = a.Id - 1;
                if (a.PunchSerial > shownPunches[index])
                {
                    shownPunches[index] = a.PunchSerial;
                    motions[index]?.PlayOnlinePunch();
                }
                if (a.Id == 1)
                {
                    shownAo[index] = aoSerials[index];
                    shownAoHits[index] = aoHitSerials[index];
                    if (aoVisual == null) aoVisual = gameObject.AddComponent<OnlineAoVisual>();
                    float fieldRemaining = snapshotAoPhase[snapshotIndex] == 3
                        ? (snapshotAoRemaining[snapshotIndex] > 0f ? snapshotAoRemaining[snapshotIndex] : 3f)
                        : 0f;
                    aoVisual.SetSnapshot(snapshotAoPhase[snapshotIndex],
                                         snapshotAoPosition[snapshotIndex], fieldRemaining);
                }
                if (a.Id == 2 && cleaveSerials[index] > shownCleaves[index])
                {
                    shownCleaves[index] = cleaveSerials[index];
                    OnlineCleaveVisual.ShowCast(sukuna);
                }
                if (a.Id == 2 && cleaveHitSerials[index] > shownCleaveHits[index])
                {
                    shownCleaveHits[index] = cleaveHitSerials[index];
                    OnlineCleaveVisual.ShowHit(gojo, sukuna);
                }
                trace?.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                               "{0},{1},{2},{3:R},{4:R},{5:R},{6:R},{7},{8},{9},{10},{11},{12}",
                                               tick, a.Id, a.LastInput, a.X, a.Y, a.Z, a.Yaw, a.Health,
                                               energies[index], defenses[index], a.PunchSerial,
                                               cleaveSerials[index], cleaveHitSerials[index]));
            }
            gojo.gameObject.SetActive(present[0]);
            sukuna.gameObject.SetActive(present[1]);
            for (int i = 0; i < 2; ++i)
                if (!present[i])
                    presentation.Remove(i);
            SnapshotReceived?.Invoke(tick, snapshot);
        }
        else
            throw new InvalidDataException();
    }
    void OnDestroy()
    {
        Disconnect();
        trace?.Dispose();
        Application.runInBackground = previousRunInBackground;
    }
}
}
