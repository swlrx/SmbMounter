using Microsoft.Win32;

namespace SmbMounter
{
    /// <summary>
    /// 开机自启动管理（注册表方式）
    /// </summary>
    public static class AutoStartHelper
    {
        private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "SmbMounter";

        /// <summary>设置或取消开机自启</summary>
        public static void SetAutoStart(bool enable)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)!;
            if (enable)
            {
                var exePath = Application.ExecutablePath;
                key.SetValue(AppName, $"\"{exePath}\" --minimized");
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
        }

        /// <summary>查询当前是否开机自启</summary>
        public static bool IsAutoStartEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false)!;
            return key.GetValue(AppName) != null;
        }
    }
}
