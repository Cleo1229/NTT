using UnityEngine;

[RequireComponent(typeof(Renderer))]
public class MarqueeScroll : MonoBehaviour
{
    public Vector2 scrollSpeed = new Vector2(0.3f, 0f);
    public Texture textureOverride; // 留空 = 用材質預設的貼圖

    private Renderer rend;
    private MaterialPropertyBlock mpb;
    private Vector2 offset;

    void Awake()
    {
        rend = GetComponent<Renderer>();
        mpb = new MaterialPropertyBlock();
    }

    void Update()
    {
        offset += scrollSpeed * Time.deltaTime;

        rend.GetPropertyBlock(mpb);
        mpb.SetVector("_ScrollOffset", offset);
        if (textureOverride != null)
            mpb.SetTexture("_TextTex", textureOverride);
        rend.SetPropertyBlock(mpb);
    }
}