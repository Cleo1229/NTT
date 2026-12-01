using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

/// <summary>
/// 提供左右手的指尖與掌心「世界座標」。
/// 真機(Quest)使用 XR Hands;Editor 沒有頭顯時會用模擬手。
/// 0 = 左手, 1 = 右手;手指 0..4 = 拇指、食指、中指、無名指、小指。
/// </summary>
[DefaultExecutionOrder(-100)]
public class HandJoints : MonoBehaviour
{
    public static HandJoints Instance { get; private set; }

    public const int Left = 0, Right = 1;

    static readonly XRHandJointID[] TipIds =
    {
        XRHandJointID.ThumbTip, XRHandJointID.IndexTip, XRHandJointID.MiddleTip,
        XRHandJointID.RingTip,  XRHandJointID.LittleTip
    };

    [Header("XR")]
    [Tooltip("XR Rig 的原點(通常是 Camera 的父物件)。留空會自動使用 Camera.main 的父物件。")]
    public Transform trackingSpace;

    [Header("Editor 模擬(沒有頭顯時使用)")]
    public bool simulateWhenNoHands = true;
    public bool forceSimulation = false;
    [Tooltip("模擬手自動開合(預覽用)")]
    public bool simAutoOscillate = true;
    public Vector2 simOscillateRange = new Vector2(0.08f, 0.7f);
    public float simOscillateSpeed = 0.5f;
    [Tooltip("索引 0 = 掌心, 1..5 = 拇指到小指指尖")]
    public Transform[] simLeft = new Transform[6];
    public Transform[] simRight = new Transform[6];
    public Transform simRoot;
    [Tooltip("只在「沒有真實手部追蹤」時顯示的預覽物件(例如測試用球球)。有頭顯且手部追蹤啟動時會自動隱藏。")]
    public GameObject[] previewOnlyObjects;

    readonly Vector3[,] tips = new Vector3[2, 5];
    readonly Vector3[] palms = new Vector3[2];
    readonly bool[] tracked = new bool[2];

    XRHandSubsystem subsystem;
    float nextSubsystemSearch;
    static readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();

    public bool UsingSimulation { get; private set; }
    public bool IsTracked(int hand) => tracked[hand];
    public bool BothTracked => tracked[0] && tracked[1];
    public Vector3 Tip(int hand, int finger) => tips[hand, finger];
    public Vector3 Palm(int hand) => palms[hand];

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    // NTT 加的:外部資料來源(專案用 Meta OVRHand 骨架,OpenXR 的 XR Hands 子系統沒開,真機上讀不到手)。
    // useExternalSource = true 時不讀子系統/模擬手,改用 SetExternalHand 每幀餵進來的資料。
    [Header("外部資料來源(NTT HandThreadsBridge 設定)")]
    public bool useExternalSource = false;

    /// <summary>外部餵入一隻手的掌心與 5 個指尖(世界座標);tracked = false 時其他參數忽略。</summary>
    public void SetExternalHand(int hand, bool isTracked, Vector3 palm, Vector3[] fingerTips)
    {
        tracked[hand] = isTracked;
        if (!isTracked) return;
        palms[hand] = palm;
        for (int f = 0; f < 5 && f < fingerTips.Length; f++) tips[hand, f] = fingerTips[f];
    }

    void Update()
    {
        if (useExternalSource)
        {
            UsingSimulation = false;
            SetPreviewVisible(false);
            return;
        }

        bool real = false;
        if (!forceSimulation)
        {
            if ((subsystem == null || !subsystem.running) && Time.unscaledTime >= nextSubsystemSearch)
            {
                nextSubsystemSearch = Time.unscaledTime + 1f;
                subsystems.Clear();
                SubsystemManager.GetSubsystems(subsystems);
                subsystem = null;
                foreach (var s in subsystems) if (s.running) { subsystem = s; break; }
            }
            if (subsystem != null && subsystem.running)
            {
                real = true;
                ReadHand(subsystem.leftHand, Left);
                ReadHand(subsystem.rightHand, Right);
            }
        }

        SetPreviewVisible(!real);

        UsingSimulation = false;
        if (!real)
        {
            if (forceSimulation || (simulateWhenNoHands && Application.isEditor && simRoot != null))
            {
                UsingSimulation = true;
                ReadSim();
            }
            else
            {
                tracked[0] = tracked[1] = false;
            }
        }
    }

    bool? previewShown;
    void SetPreviewVisible(bool show)
    {
        if (previewShown == show || previewOnlyObjects == null) return;
        previewShown = show;
        foreach (var o in previewOnlyObjects) if (o != null) o.SetActive(show);
    }

    Vector3 ToWorld(Vector3 local)
    {
        Transform ts = trackingSpace;
        if (ts == null && Camera.main != null) ts = Camera.main.transform.parent;
        return ts != null ? ts.TransformPoint(local) : local;
    }

    void ReadHand(XRHand hand, int i)
    {
        tracked[i] = hand.isTracked;
        if (!hand.isTracked) return;

        if (hand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose palmPose))
            palms[i] = ToWorld(palmPose.position);
        for (int f = 0; f < 5; f++)
            if (hand.GetJoint(TipIds[f]).TryGetPose(out Pose p))
                tips[i, f] = ToWorld(p.position);
    }

    void ReadSim()
    {
        if (simAutoOscillate && simLeft[0] != null && simRight[0] != null && simRoot != null)
        {
            float k = 0.5f + 0.5f * Mathf.Sin(Time.time * simOscillateSpeed * Mathf.PI * 2f);
            float d = Mathf.Lerp(simOscillateRange.x, simOscillateRange.y, k);
            simLeft[0].position = simRoot.position - simRoot.right * (d * 0.5f);
            simRight[0].position = simRoot.position + simRoot.right * (d * 0.5f);
        }
        ReadSimHand(simLeft, Left);
        ReadSimHand(simRight, Right);
    }

    void ReadSimHand(Transform[] t, int i)
    {
        if (t == null || t.Length < 6 || t[0] == null) { tracked[i] = false; return; }
        tracked[i] = true;
        palms[i] = t[0].position;
        for (int f = 0; f < 5; f++) if (t[f + 1] != null) tips[i, f] = t[f + 1].position;
    }

    /// <summary>建立可在 Scene 視窗拖動的模擬手(掌心 + 5 指尖)。</summary>
    [ContextMenu("Build Simulated Hands")]
    public void BuildSimHands()
    {
        if (simRoot != null) DestroyImmediate(simRoot.gameObject);

        var root = new GameObject("SimHands").transform;
        root.SetParent(transform, false);
        Vector3 pos = new Vector3(0f, 1.2f, 0.6f);
        var cam = Camera.main;
        if (cam != null) pos = cam.transform.position + cam.transform.forward * 0.5f + Vector3.down * 0.2f;
        root.position = pos;
        root.rotation = cam != null ? Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f) : Quaternion.identity;
        simRoot = root;

        Vector3[] right =
        {
            new Vector3(-0.05f, 0f, 0.05f), new Vector3(-0.03f, 0f, 0.10f), new Vector3(0f, 0f, 0.11f),
            new Vector3(0.03f, 0f, 0.10f),  new Vector3(0.055f, 0f, 0.085f)
        };

        simLeft = BuildSimHand(root, "L", -0.2f, right, true);
        simRight = BuildSimHand(root, "R", 0.2f, right, false);
    }

    Transform[] BuildSimHand(Transform root, string label, float x, Vector3[] offsets, bool mirror)
    {
        var arr = new Transform[6];
        var palm = new GameObject("Palm_" + label).transform;
        palm.SetParent(root, false);
        palm.localPosition = new Vector3(x, 0f, 0f);
        arr[0] = palm;
        string[] names = { "Thumb", "Index", "Middle", "Ring", "Little" };
        for (int f = 0; f < 5; f++)
        {
            var tip = new GameObject(names[f] + "Tip_" + label).transform;
            tip.SetParent(palm, false);
            Vector3 o = offsets[f];
            if (mirror) o.x = -o.x;
            tip.localPosition = o;
            arr[f + 1] = tip;
        }
        return arr;
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !UsingSimulation) return;
        Gizmos.color = Color.cyan;
        for (int h = 0; h < 2; h++)
        {
            if (!tracked[h]) continue;
            Gizmos.DrawWireSphere(palms[h], 0.02f);
            for (int f = 0; f < 5; f++) Gizmos.DrawSphere(tips[h, f], 0.008f);
        }
    }
}
