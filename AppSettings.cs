using System.IO;
using System.Text.Json;


namespace YTMusicPopup
{
    public class AppSettings
    {
        // Simple arrow keys work when the popup has focus
        public bool ShortcutsWhenActive { get; set; } = true;


        // Ctrl + arrow keys work even when the popup is in standby (tray)
        public bool ShortcutsInStandby { get; set; } = false;


        public bool AlwaysOnTop { get; set; } = true;


        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "YTMusicPopup",
            "settings.json");


        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                    return new AppSettings();


                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }


        public void Save()
        {
            try
            {
                string? directory = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);


                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
            }
            catch
            {
                // Invalid settings should not crash the application
            }
        }
    }
}