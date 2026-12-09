namespace Aura.Cinematic
{
    /// <summary>
    /// 演出カメラ再生中に別の演出が要求されたときのキュー制御方式
    /// </summary>
    public enum CinematicQueueMode
    {
        /// <summary>現在の演出が終わったあとに順番待ちで再生する</summary>
        Enqueue,

        /// <summary>すでに演出再生中の場合は新しい要求を無視する</summary>
        IgnoreIfPlaying,

        /// <summary>現在の演出を中断し、新しい演出を即座に割り込み再生する</summary>
        Interrupt
    }
}
