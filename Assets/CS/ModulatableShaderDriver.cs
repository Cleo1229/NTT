using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 讓 ModulatableObject 的 shader 數值跟著手的開合度連動。
/// 例如 object shader 的「位移強度」(屬性名 "_"):手掌張開 → 變大,合掌 → 變小。
/// 沒被吸附時使用「未吸附數值」(預設 = 材質原本設定的值)。
/// 使用 MaterialPropertyBlock,不會產生新的材質實體,也不會改到材質檔。
/// </summary>
[RequireComponent(typeof(ModulatableObject))]
[DisallowMultipleComponent]
public class ModulatableShaderDriver : MonoBehaviour
{
    [Header("要驅動的 shader 屬性")]
    [Tooltip("Shader 內部屬性名。位移強度的內部名稱是 \"_\"(底線)。")]
    public string propertyName = "_";

    [Header("數值")]
    [Tooltip("合掌時的數值(小)")]
    public float closedValue = 0.01f;
    [Tooltip("張開手掌時的數值(大)")]
    public float openValue = 0.12f;
    [Tooltip("沒被吸附時,直接使用材質原本的數值")]
    public bool detachedUsesMaterialValue = true;
    [Tooltip("沒被吸附且不使用材質原值時的數值")]
    public float detachedValue = 0f;
    [Tooltip("數值變化的平滑速度(越大越快)")]
    public float smooth = 8f;

    [Header("目標 Renderer (留空 = 自動抓子物件中有此屬性的)")]
    public Renderer[] renderers;

    struct Slot
    {
        public Renderer renderer;
        public int materialIndex;
        public float baseValue;
        public MaterialPropertyBlock block;
    }

    ModulatableObject mod;
    readonly List<Slot> slots = new List<Slot>();
    int propId;
    float current;
    bool initialized;

    void Awake()
    {
        mod = GetComponent<ModulatableObject>();
    }

    void OnEnable()
    {
        Build();
    }

    void OnDisable()
    {
        // 還原:清掉 PropertyBlock
        foreach (var s in slots)
            if (s.renderer != null) s.renderer.SetPropertyBlock(null, s.materialIndex);
        slots.Clear();
        initialized = false;
    }

    [ContextMenu("Rebuild")]
    public void Build()
    {
        slots.Clear();
        propId = Shader.PropertyToID(propertyName);
        var list = (renderers != null && renderers.Length > 0) ? renderers : GetComponentsInChildren<Renderer>(true);
        foreach (var r in list)
        {
            if (r == null) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty(propId)) continue;
                slots.Add(new Slot
                {
                    renderer = r,
                    materialIndex = i,
                    baseValue = m.GetFloat(propId),
                    block = new MaterialPropertyBlock()
                });
            }
        }
        current = 0f;
        values = null;
        initialized = false;
    }

    void Update()
    {
        if (mod == null || slots.Count == 0) return;

        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            if (s.renderer == null) continue;

            float detached = detachedUsesMaterialValue ? s.baseValue : detachedValue;
            float target = mod.IsAttached ? Mathf.Lerp(closedValue, openValue, mod.Modulation) : detached;

            // 每個 slot 各自平滑 (用 current 只當第一個 slot 的初始化)
            if (!initialized) current = detached;
            float k = 1f - Mathf.Exp(-smooth * Time.deltaTime);
            float v = Mathf.Lerp(CurrentOf(i, detached), target, k);
            SetCurrent(i, v);

            s.renderer.GetPropertyBlock(s.block, s.materialIndex);
            s.block.SetFloat(propId, v);
            s.renderer.SetPropertyBlock(s.block, s.materialIndex);
        }
        initialized = true;
    }

    // 每個 slot 的目前值
    float[] values;
    float CurrentOf(int i, float fallback)
    {
        if (values == null || values.Length != slots.Count)
        {
            values = new float[slots.Count];
            for (int j = 0; j < values.Length; j++) values[j] = float.NaN;
        }
        if (float.IsNaN(values[i])) values[i] = fallback;
        return values[i];
    }
    void SetCurrent(int i, float v) { values[i] = v; }
}
