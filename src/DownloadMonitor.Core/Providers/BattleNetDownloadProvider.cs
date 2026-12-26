using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DownloadMonitor.Core
{
    public sealed class BattleNetDownloadProvider : IDownloadProvider
    {
        private readonly IFileSystem _fileSystem;
        private readonly IHttpGetClient _http;
        private readonly IClock _clock;
        private readonly IGameCatalog? _catalog;
        private readonly SpeedEstimator _speed;
        private readonly IProcessIoSampler _ioSampler;
        private readonly IoProgressTracker _ioProgress = new IoProgressTracker();
        private readonly string? _agentDirectory;
        private readonly string _baseUrl;
        private DateTime _agentForbiddenUntil = DateTime.MinValue;
        private readonly Dictionary<string, long> _previousBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DownloadStatus> _lastLive = new Dictionary<string, DownloadStatus>(StringComparer.OrdinalIgnoreCase);
        private long _lastWriteBytes;
        private bool _hasWriteSample;

        public BattleNetDownloadProvider(
            IFileSystem fileSystem,
            IHttpGetClient http,
            IClock clock,
            string? agentDirectory,
            string? baseUrl = null,
            IGameCatalog? catalog = null,
            SpeedEstimator? speed = null,
            IProcessIoSampler? ioSampler = null)
        {
            _fileSystem = fileSystem;
            _http = http;
            _clock = clock;
            _agentDirectory = agentDirectory;
            _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "http://127.0.0.1:1120" : baseUrl!.TrimEnd('/');
            _catalog = catalog;
            _speed = speed ?? new SpeedEstimator();
            _ioSampler = ioSampler ?? NullProcessIoSampler.Instance;
        }

        public StoreKind Store => StoreKind.BattleNet;

        public bool LastAgentForbidden { get; private set; }

        public bool IsAvailable
        {
            get
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(_agentDirectory) && _fileSystem.DirectoryExists(_agentDirectory!))
                    {
                        return true;
                    }

                    var probe = _http.Get(_baseUrl + "/agent", AgentHeaders(null));
                    return probe.Success || probe.StatusCode == 403;
                }
                catch
                {
                    return false;
                }
            }
        }

        public IReadOnlyList<DownloadStatus> Poll()
        {
            LastAgentForbidden = false;
            var results = new List<DownloadStatus>();
            try
            {
                var now = _clock.UtcNow;
                var writeBytes = IoProgressFallback.SampleWrite(_ioSampler, StoreProcessNames.BattleNet);
                var ioDelta = _hasWriteSample && writeBytes > _lastWriteBytes ? writeBytes - _lastWriteBytes : 0;
                _lastWriteBytes = writeBytes;
                _hasWriteSample = true;
                if (now < _agentForbiddenUntil)
                {
                    LastAgentForbidden = true;
                    return PollFolderFallback(now, writeBytes, ioDelta);
                }

                var products = DiscoverProducts();
                var agent = _http.Get(_baseUrl + "/agent", AgentHeaders(null));
                if (agent.ConnectionFailed)
                {
                    return PollFolderFallback(now, writeBytes, ioDelta);
                }

                if (agent.StatusCode == 403)
                {
                    LastAgentForbidden = true;
                    _agentForbiddenUntil = now.AddSeconds(30);
                    return PollFolderFallback(now, writeBytes, ioDelta);
                }

                string? token = null;
                if (agent.Success)
                {
                    using (var document = JsonHelp.TryParse(agent.Body))
                    {
                        if (document != null)
                        {
                            token = JsonHelp.GetString(document.RootElement, "authorization");
                        }
                    }
                }

                if (products.Count == 0)
                {
                    products.AddRange(ReadGameList(token));
                }

                foreach (var product in products)
                {
                    var install = _http.Get(_baseUrl + "/install/" + Uri.EscapeDataString(product), AgentHeaders(token));
                    if (install.StatusCode == 403)
                    {
                        LastAgentForbidden = true;
                        _agentForbiddenUntil = now.AddSeconds(30);
                        return PollFolderFallback(now, writeBytes, ioDelta);
                    }

                    if (install.StatusCode == 404 || install.ConnectionFailed)
                    {
                        var update = TryReadUpdateProgress(product, token, now);
                        if (update != null)
                        {
                            results.Add(update);
                        }

                        continue;
                    }

                    if (!install.Success)
                    {
                        continue;
                    }

                    var status = ParseInstall(product, install.Body, now);
                    if (status != null)
                    {
                        FillInstallDir(status, token);
                        ClassifyIdle(status);
                        IoProgressFallback.Apply(status, _ioProgress, product, writeBytes);
                        ProgressMath.ApplySpeedAndEta(status, _speed, product, now, status.BytesPerSecond);
                        RememberLive(status);
                        results.Add(status);
                    }
                }
            }
            catch
            {
                return new List<DownloadStatus>();
            }

            return results;
        }

        public static DownloadStatus? ParseInstall(string product, string json, DateTime now)
        {
            using (var document = JsonHelp.TryParse(json))
            {
                if (document == null || document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                var root = document.RootElement;
                var paused = JsonHelp.GetBoolean(root, "paused");
                var progress = JsonHelp.GetDouble(root, "progress");
                var installed = JsonHelp.GetBoolean(root, "installed");
                var rate = JsonHelp.GetDouble(root, "download_rate");
                var current = JsonHelp.SumNumberArray(root, "download_current");
                var total = JsonHelp.SumNumberArray(root, "download_total");
                var remaining = JsonHelp.GetInt64(root, "download_remaining");

                var phase = paused ? DownloadPhase.Paused : DownloadPhase.Downloading;
                var idle = !paused &&
                           (!progress.HasValue || progress.Value <= 0) &&
                           (!rate.HasValue || rate.Value <= 0) &&
                           current <= 0;
                if (idle)
                {
                    phase = DownloadPhase.Queued;
                }

                return new DownloadStatus
                {
                    Store = StoreKind.BattleNet,
                    StoreGameId = product,
                    Name = product,
                    Kind = installed ? DownloadKind.Update : DownloadKind.Install,
                    Phase = phase,
                    Progress = progress.HasValue ? Clamp01(progress.Value) : (double?)null,
                    BytesDone = current > 0 ? current : (long?)null,
                    BytesTotal = total > 0 ? total : remaining,
                    BytesPerSecond = rate,
                    IsEstimate = false,
                    UpdatedAt = now
                };
            }
        }

        private DownloadStatus? TryReadUpdateProgress(string product, string? token, DateTime now)
        {
            var game = _http.Get(_baseUrl + "/game/" + Uri.EscapeDataString(product), AgentHeaders(token));
            if (!game.Success)
            {
                return null;
            }

            using (var document = JsonHelp.TryParse(game.Body))
            {
                if (document == null)
                {
                    return null;
                }

                var progress = JsonHelp.GetDouble(document.RootElement, "update_progress");
                var installed = JsonHelp.GetBoolean(document.RootElement, "installed");
                if (!progress.HasValue || progress.Value >= 0.999 || !installed)
                {
                    return null;
                }

                return new DownloadStatus
                {
                    Store = StoreKind.BattleNet,
                    StoreGameId = product,
                    Name = product,
                    InstallDirectory = JsonHelp.GetString(document.RootElement, "install_dir") ?? string.Empty,
                    Kind = DownloadKind.Update,
                    Phase = DownloadPhase.Downloading,
                    Progress = Clamp01(progress.Value),
                    IsEstimate = false,
                    UpdatedAt = now
                };
            }
        }

        private void FillInstallDir(DownloadStatus status, string? token)
        {
            var game = _http.Get(_baseUrl + "/game/" + Uri.EscapeDataString(status.StoreGameId), AgentHeaders(token));
            if (!game.Success)
            {
                return;
            }

            using (var document = JsonHelp.TryParse(game.Body))
            {
                if (document == null)
                {
                    return;
                }

                status.InstallDirectory = JsonHelp.GetString(document.RootElement, "install_dir") ?? status.InstallDirectory;
            }
        }

        private List<string> DiscoverProducts()
        {
            var products = new List<string>();
            if (string.IsNullOrWhiteSpace(_agentDirectory) || !_fileSystem.DirectoryExists(_agentDirectory!))
            {
                return products;
            }

            foreach (var buildInfo in _fileSystem.EnumerateFiles(_agentDirectory!, ".build.info", true))
            {
                foreach (var product in ParseBuildInfo(SafeRead(buildInfo)))
                {
                    if (!products.Contains(product))
                    {
                        products.Add(product);
                    }
                }
            }

            var productDb = IoPath.Combine(_agentDirectory!, "product.db");
            if (_fileSystem.FileExists(productDb))
            {
                foreach (var product in ExtractProductIds(SafeRead(productDb)))
                {
                    if (!products.Contains(product))
                    {
                        products.Add(product);
                    }
                }
            }

            return products;
        }

        public static IReadOnlyList<string> ParseBuildInfo(string text)
        {
            var products = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return products;
            }

            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
            {
                return products;
            }

            var headers = lines[0].Split('|');
            var productIndex = -1;
            for (var i = 0; i < headers.Length; i++)
            {
                var name = headers[i].Split('!')[0];
                if (string.Equals(name, "Product", StringComparison.OrdinalIgnoreCase))
                {
                    productIndex = i;
                    break;
                }
            }

            if (productIndex < 0)
            {
                return products;
            }

            for (var lineIndex = 1; lineIndex < lines.Length; lineIndex++)
            {
                var cols = lines[lineIndex].Split('|');
                if (productIndex < cols.Length && !string.IsNullOrWhiteSpace(cols[productIndex]))
                {
                    products.Add(cols[productIndex].Trim());
                }
            }

            return products;
        }

        private List<string> ReadGameList(string? token)
        {
            var products = new List<string>();
            var response = _http.Get(_baseUrl + "/game", AgentHeaders(token));
            if (response.StatusCode == 403)
            {
                LastAgentForbidden = true;
                return products;
            }

            if (!response.Success)
            {
                return products;
            }

            using (var document = JsonHelp.TryParse(response.Body))
            {
                if (document == null || document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return products;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    products.Add(property.Name);
                }
            }

            return products;
        }

        private string SafeRead(string path)
        {
            try
            {
                return _fileSystem.ReadAllText(path);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static IEnumerable<string> ExtractProductIds(string text)
        {
            // product.db is protobuf. Without a schema we only pick readable product tokens.
            var tokens = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return tokens;
            }

            var current = new System.Text.StringBuilder();
            foreach (var c in text)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '.')
                {
                    current.Append(c);
                }
                else
                {
                    FlushToken(current, tokens);
                }
            }

            FlushToken(current, tokens);
            return tokens;
        }

        private static void FlushToken(System.Text.StringBuilder current, List<string> tokens)
        {
            if (current.Length >= 2 && current.Length <= 32)
            {
                var value = current.ToString();
                if (LooksLikeProduct(value) && !tokens.Contains(value))
                {
                    tokens.Add(value);
                }
            }

            current.Clear();
        }

        private static bool LooksLikeProduct(string value)
        {
            if (string.Equals(value, "wow", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "d3", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "s2", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "hero", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "pro", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "wtcg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "osi", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "zeus", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "fenris", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "rtro", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "anbs", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "odin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return value.StartsWith("wow", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("hs_", StringComparison.OrdinalIgnoreCase);
        }

        private static Dictionary<string, string> AgentHeaders(string? token)
        {
            var headers = new Dictionary<string, string>
            {
                { "User-Agent", "phoenix-agent/1.0" }
            };
            if (!string.IsNullOrWhiteSpace(token))
            {
                headers["Authorization"] = token!;
            }

            return headers;
        }

        private static double Clamp01(double value)
        {
            return ProgressMath.Clamp01(value);
        }

        private static void ClassifyIdle(DownloadStatus status)
        {
            if (status.Phase == DownloadPhase.Paused)
            {
                return;
            }

            var idle = (!status.Progress.HasValue || status.Progress.Value <= 0) &&
                       (!status.BytesPerSecond.HasValue || status.BytesPerSecond.Value <= 0) &&
                       (!status.BytesDone.HasValue || status.BytesDone.Value <= 0);
            if (idle)
            {
                status.Phase = DownloadPhase.Queued;
            }
        }

        private void RememberLive(DownloadStatus status)
        {
            if (status == null || string.IsNullOrWhiteSpace(status.StoreGameId))
            {
                return;
            }

            _lastLive[status.StoreGameId] = status.Clone();
        }

        private IReadOnlyList<DownloadStatus> PollFolderFallback(DateTime now, long writeBytes, long ioDelta)
        {
            var results = new List<DownloadStatus>();
            if (_catalog == null)
            {
                return results;
            }

            IReadOnlyList<GameMatchInput> games;
            try
            {
                games = _catalog.GetGames() ?? Array.Empty<GameMatchInput>();
            }
            catch
            {
                return results;
            }

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in games)
            {
                if (game.Store != StoreKind.BattleNet || string.IsNullOrWhiteSpace(game.InstallDirectory))
                {
                    continue;
                }

                DirectoryMetrics metrics;
                try
                {
                    metrics = _fileSystem.GetDirectoryMetrics(game.InstallDirectory);
                }
                catch
                {
                    continue;
                }

                if (!metrics.Exists)
                {
                    continue;
                }

                var key = string.IsNullOrWhiteSpace(game.StoreGameId) ? game.PlayniteGameId.ToString("N") : game.StoreGameId;
                var grew = _previousBytes.TryGetValue(key, out var previous) && metrics.TotalBytes > previous + 64 * 1024;
                _previousBytes[key] = metrics.TotalBytes;
                keys.Add(key);
                var ioMoved = ioDelta > 0 && _lastLive.ContainsKey(key);
                if (!grew && !ioMoved)
                {
                    continue;
                }

                double? progress = null;
                long? total = null;
                if (game.InstallSize.HasValue && game.InstallSize.Value > 0)
                {
                    total = (long)Math.Min(game.InstallSize.Value, (ulong)long.MaxValue);
                    progress = Math.Min(1d, (double)metrics.TotalBytes / game.InstallSize.Value);
                }

                var status = new DownloadStatus
                {
                    Store = StoreKind.BattleNet,
                    StoreGameId = game.StoreGameId,
                    PlayniteGameId = game.PlayniteGameId,
                    Name = game.Name,
                    InstallDirectory = game.InstallDirectory,
                    Kind = game.IsInstalled ? DownloadKind.Update : DownloadKind.Install,
                    Phase = DownloadPhase.Downloading,
                    Progress = progress,
                    BytesDone = metrics.TotalBytes,
                    BytesTotal = total,
                    IsEstimate = true,
                    UpdatedAt = now
                };
                IoProgressFallback.Apply(status, _ioProgress, key, writeBytes);
                ProgressMath.ApplySpeedAndEta(status, _speed, key, now, null);
                RememberLive(status);
                results.Add(status);
            }

            _speed.ForgetMissing(keys);
            _ioProgress.ForgetMissing(keys);
            return results;
        }
    }
}
