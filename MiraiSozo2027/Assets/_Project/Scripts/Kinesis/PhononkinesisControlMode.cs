namespace Aura.Kinesis
{
    /// <summary>念力の操作方法。Phononkinesis の Inspector で切り替える。</summary>
    public enum PhononkinesisControlMode
    {
        HoldToCarry, // 新版：ボタンを押している間だけ、画面中央に近い物を持つ
        LegacyToggle // 旧版：ボタンで狙うモードに入り、決定ボタンで掴む・離す
    }
}
