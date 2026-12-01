using UnityEditor;

namespace NTT.EditorTools
{
    /// <summary>
    /// 專案固定用 Keystore/ntt_debug.keystore 簽 APK（見 Keystore/README.md），讓任何一台電腦 build 出來的簽章
    /// 都跟頭盔上現有的一樣、可以直接覆蓋安裝。Unity 不把 keystore 密碼存進專案，每次開 Editor 會清空，
    /// 這裡自動填回 Android debug keystore 的預設密碼，build 前不用手動輸入。
    /// </summary>
    [InitializeOnLoad]
    internal static class NttKeystorePasswords
    {
        private const string KeystoreFileName = "ntt_debug.keystore";
        private const string DebugPassword = "android";

        static NttKeystorePasswords()
        {
            if (!PlayerSettings.Android.useCustomKeystore ||
                !PlayerSettings.Android.keystoreName.EndsWith(KeystoreFileName))
            {
                return;
            }

            PlayerSettings.Android.keystorePass = DebugPassword;
            PlayerSettings.Android.keyaliasPass = DebugPassword;
        }
    }
}
