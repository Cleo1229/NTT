namespace NTT.Network
{
    /// <summary>/layer/state 的一組（doc/02）：某個物件某個槽目前放第幾軌、這軌在 CUE 第幾秒開始。</summary>
    public struct LayerSlotState
    {
        public int ObjectId;
        public int Slot;
        /// <summary>音檔編號 1–12；0 = 這一槽沒有聲音。</summary>
        public int Track;
        /// <summary>這軌在目前 CUE 的第幾秒開始（兩台頭盔依此對齊播放位置）。</summary>
        public float StartElapsed;
    }
}
