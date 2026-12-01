using UnityEngine;

/// <summary>
/// 掛在「單一物件」上。負責用 MaterialPropertyBlock 控制該物件材質的
/// 貼圖(TexA / TexB)跟過渡進度(_Blend),全部都能在這個元件的 Inspector
/// 直接拖曳/調整,不需要進 Shader Graph 或去改共用的 Material 資產。
/// 因為用 MaterialPropertyBlock,場景中所有物件仍然共用同一份 Material 跟
/// Shader,不會產生材質實例爆炸、也不會打斷 SRP Batcher。
///
/// 前提:Shader Graph 裡 TextureA / TextureB / Blend 三個屬性的 Reference
/// 名稱要跟下面三個 PropertyToID 字串完全一致(去 Blackboard 點開屬性,看
/// Node Settings 的 Reference 欄位確認)。
/// </summary>
[RequireComponent(typeof(Renderer))]
public class TextureCrossfadeTarget : MonoBehaviour
{
    // 如果 Shader Graph 裡的 Reference 名稱跟這裡不一樣,改成對應的名字
    private static readonly int TexAID = Shader.PropertyToID("_TextureA");
    private static readonly int TexBID = Shader.PropertyToID("_TextureB");
    private static readonly int BlendID = Shader.PropertyToID("_Blend");

    [Header("貼圖")]
    public Texture2D texA;
    public Texture2D texB;

    [Header("過渡控制")]
    [Range(0f, 1f)]
    [Tooltip("目前的過渡進度,0 = 完全 TexA,1 = 完全 TexB")]
    public float blend = 0f;

    [Tooltip("跟全域 Slider 之間的偏移量,只有透過 SetBlend() 被 Manager 驅動時才會套用")]
    [Range(-1f, 1f)]
    public float blendOffset = 0f;

    private Renderer _renderer;
    private MaterialPropertyBlock _mpb;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _mpb = new MaterialPropertyBlock();
        ApplyAll();
    }

    /// <summary>由外部(Manager/Slider)呼叫,套用全域過渡進度 + 自己的 offset。</summary>
    public void SetBlend(float globalBlend)
    {
        blend = Mathf.Clamp01(globalBlend + blendOffset);
        ApplyAll();
    }

    /// <summary>直接設定這個物件自己的 blend 值(不套用 offset)。</summary>
    public void SetBlendDirect(float value)
    {
        blend = Mathf.Clamp01(value);
        ApplyAll();
    }

    /// <summary>把貼圖跟數值一次套用到 MaterialPropertyBlock。</summary>
    private void ApplyAll()
    {
        if (_renderer == null) _renderer = GetComponent<Renderer>();
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        _renderer.GetPropertyBlock(_mpb);
        if (texA != null) _mpb.SetTexture(TexAID, texA);
        if (texB != null) _mpb.SetTexture(TexBID, texB);
        _mpb.SetFloat(BlendID, blend);
        _renderer.SetPropertyBlock(_mpb);
    }

#if UNITY_EDITOR
    // 在 Inspector 拖動 texA / texB / blend 任何一個欄位,都會即時預覽(僅編輯器內)
    private void OnValidate()
    {
        ApplyAll();
    }
#endif
}