using System;
using System.IO;
using System.Text;
using System.Text.Json;
using WPMOverlay.Models;

namespace WPMOverlay.Services
{
    public class SettingsService
    {
        private static readonly UTF8Encoding Utf8NoBom = new(false);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        private static readonly string DefaultSettingsFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WPMOverlay");

        private static readonly string DefaultSettingsFilePath = Path.Combine(DefaultSettingsFolder, "config.json");

        private readonly string _settingsFilePath;

        public AppSettings CurrentSettings { get; private set; }

        public event Action<AppSettings>? SettingsUpdated;

        public SettingsService(string? settingsFilePath = null)
        {
            _settingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
                ? DefaultSettingsFilePath
                : settingsFilePath;

            CurrentSettings = Load();
        }

        public AppSettings Load()
        {
            bool fileExists = File.Exists(_settingsFilePath);
            if (!fileExists)
            {
                CurrentSettings = AppSettings.CreateDefault();
                Save();
                return CurrentSettings;
            }

            try
            {
                string json = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                {
                    settings.Sanitize();
                    CurrentSettings = settings;
                    return CurrentSettings;
                }
            }
            catch (IOException ex)
            {
                // Transient file lock (e.g., AV/backup): keep in-memory defaults without overwriting disk
                AppLogger.LogError("SettingsService.Load(IO)", ex);
                CurrentSettings = AppSettings.CreateDefault();
                return CurrentSettings;
            }
            catch (UnauthorizedAccessException ex)
            {
                AppLogger.LogError("SettingsService.Load(Access)", ex);
                CurrentSettings = AppSettings.CreateDefault();
                return CurrentSettings;
            }
            catch (JsonException ex)
            {
                AppLogger.LogError("SettingsService.Load(Json)", ex);
                BackupCorruptConfig();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SettingsService.Load", ex);
                BackupCorruptConfig();
            }

            // JSON was null or corrupt: preserve backup above, then reset safely
            CurrentSettings = AppSettings.CreateDefault();
            Save();
            return CurrentSettings;
        }

        private void BackupCorruptConfig()
        {
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    string backupPath = $"{_settingsFilePath}.corrupt.{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                    File.Copy(_settingsFilePath, backupPath, overwrite: true);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SettingsService.BackupCorruptConfig", ex);
            }
        }

        public void Save()
        {
            try
            {
                CurrentSettings.Sanitize();

                string? folder = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                string json = JsonSerializer.Serialize(CurrentSettings, JsonOptions);
                string tempPath = _settingsFilePath + ".tmp";
                File.WriteAllText(tempPath, json, Utf8NoBom);
                File.Move(tempPath, _settingsFilePath, overwrite: true);

                SettingsUpdated?.Invoke(CurrentSettings);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SettingsService.Save", ex);
            }
        }

        public void UpdateSettings(Action<AppSettings> updateAction)
        {
            updateAction(CurrentSettings);
            Save();
        }
    }
}
