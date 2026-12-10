using System.Diagnostics;
using System.Text.Json;

namespace SmbMounter
{
    /// <summary>
    /// 配置文件读写（JSON）
    /// </summary>
    public static class ConfigManager
    {
        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmbMounter");

        private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
                    config.Drives = config.Drives?.Where(d => d != null).ToList() ?? new();
                    config.MountDelaySeconds = Math.Clamp(config.MountDelaySeconds, 0, 120);
                    config.RetryCount = Math.Clamp(config.RetryCount, 0, 20);
                    config.RetryIntervalSeconds = Math.Clamp(config.RetryIntervalSeconds, 1, 60);
                    return config;
                }
            }
            catch { }
            return new AppConfig();
        }

        public static void Save(AppConfig config)
        {
            Directory.CreateDirectory(ConfigDir);
            var json = JsonSerializer.Serialize(config, JsonOptions);
            var temp = Path.Combine(ConfigDir, $"config-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(temp, json);
                File.Move(temp, ConfigPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        /// <summary>打开配置文件所在目录</summary>
        public static void OpenConfigFolder()
        {
            Directory.CreateDirectory(ConfigDir);
            Process.Start("explorer.exe", ConfigDir);
        }
    }
}