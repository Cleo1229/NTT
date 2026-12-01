namespace NTT.Common
{
    /// <summary>
    /// 把「捏住不放 N 秒」這件事做得對手部追蹤雜訊更寬容。
    ///
    /// OVRHand.GetFingerIsPinching 在捏合中途很容易因為手指互相遮擋，短暫一兩個 frame
    /// 回報 IsDataValid=false／沒偵測到捏合，如果每次都立刻把計時歸零，使用者會覺得
    /// 「明明捏著不放，卻一直觸發不了」。這裡加一段容錯時間：短暫斷開不會馬上重置，
    /// 容錯用完才真的算放開。
    /// </summary>
    public sealed class PinchHoldTracker
    {
        private readonly float _requiredHoldSeconds;
        private readonly float _graceSeconds;

        private float _held;
        private float _graceRemaining;

        public PinchHoldTracker(float requiredHoldSeconds, float graceSeconds)
        {
            _requiredHoldSeconds = requiredHoldSeconds;
            _graceSeconds = graceSeconds;
        }

        /// <summary>這一幀呼叫一次。回傳是否剛好達成持續時間門檻（達成後會自動重置）。</summary>
        public bool Update(bool isPinching, float deltaTime)
        {
            if (isPinching)
            {
                _held += deltaTime;
                _graceRemaining = _graceSeconds;
            }
            else if (_graceRemaining > 0f)
            {
                _graceRemaining -= deltaTime;
            }
            else
            {
                _held = 0f;
            }

            if (_held < _requiredHoldSeconds)
            {
                return false;
            }

            Reset();
            return true;
        }

        public void Reset()
        {
            _held = 0f;
            _graceRemaining = 0f;
        }
    }
}
