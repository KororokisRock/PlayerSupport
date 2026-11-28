using System;
using System.IO;
using System.Text.Json;
using PlayerSupportClient.Models;

namespace PlayerSupportClient.Services
{
    public static class ConfigService
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        private static AppConfig? _current;

        public static string ConfigFilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

        public static AppConfig Current => _current ??= Load();

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigFilePath))
                {
                    var defaultConfig = new AppConfig();
                    File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(defaultConfig, _jsonOptions));
                    _current = defaultConfig;
                    return _current;
                }

                string json = File.ReadAllText(ConfigFilePath);
                var parsed = JsonSerializer.Deserialize<AppConfig>(json, _jsonOptions);
                _current = parsed ?? new AppConfig();

                if (_current.Server == null)
                    _current.Server = new ServerConfig();
                if (_current.Server.TimeoutSeconds <= 0)
                    _current.Server.TimeoutSeconds = 15;
                if (_current.ChatRefreshIntervalSeconds <= 0)
                    _current.ChatRefreshIntervalSeconds = 5;

                return _current;
            }
            catch
            {
                _current = new AppConfig();
                return _current;
            }
        }
    }
}
