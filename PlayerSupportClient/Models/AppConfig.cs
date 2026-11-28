namespace PlayerSupportClient.Models
{
    public class AppConfig
    {
        public bool UseMockData { get; set; } = true;
        public ServerConfig Server { get; set; } = new();
        public int ChatRefreshIntervalSeconds { get; set; } = 5;
    }

    public class ServerConfig
    {
        public string Protocol { get; set; } = "http";
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 8080;
        public string ApiPrefix { get; set; } = "app";
        public int TimeoutSeconds { get; set; } = 15;

        public string BuildBaseUrl()
        {
            string protocol = string.IsNullOrWhiteSpace(Protocol) ? "http" : Protocol.Trim();
            string host = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim();
            return Port > 0 ? $"{protocol}://{host}:{Port}/" : $"{protocol}://{host}/";
        }

        public string BuildEndpoint(string relativePath)
        {
            string prefix = (ApiPrefix ?? string.Empty).Trim('/');
            string path = (relativePath ?? string.Empty).TrimStart('/');
            return string.IsNullOrEmpty(prefix) ? path : $"{prefix}/{path}";
        }
    }
}
