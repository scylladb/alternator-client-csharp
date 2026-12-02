// Copyright ScyllaDB, Inc.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

namespace ScyllaDB.Alternator
{
    using ScyllaDB.Alternator.KeyRouting;
    using ScyllaDB.Alternator.Routing;

    public class AlternatorConfig
    {
        public const int DefaultMinCompressionSizeBytes = 1024;
        public const long DefaultActiveRefreshIntervalMs = 1000;
        public const long DefaultIdleRefreshIntervalMs = 60000;
        public const int DefaultMaxConnections = 400;
        public const long DefaultConnectionMaxIdleTimeMs = 600000;
        public const long DefaultConnectionTimeToLiveMs = 0;
        public const long DefaultConnectionAcquisitionTimeoutMs = 10000;
        public const long DefaultConnectionTimeoutMs = 15000;
        public const long DefaultHttpClientTimeoutMs = DefaultConnectionTimeoutMs;
        public const int DefaultConsecutiveServerErrorThreshold = 10;
        public const int DefaultQuarantineSuccessThreshold = 10;
        public const long DefaultDownNodeProbePeriodMs = 30000;
        public const int DefaultQuarantinedNodeSamplingInterval = 10;
        public const long DefaultServerRequestTimeoutThresholdMs = 9000;
        public const int RecommendedPartitionKeyDiscoveryMaxRetries = 3;
        public const long RecommendedPartitionKeyDiscoveryInitialDelayMs = 100;
        public const long RecommendedPartitionKeyDiscoveryMaxDelayMs = 2000;
        public const long RecommendedPartitionKeyDiscoveryCooldownMs = 5 * 60 * 1000;

#pragma warning disable SA1310, IDE1006
        public const int DEFAULT_MIN_COMPRESSION_SIZE_BYTES = DefaultMinCompressionSizeBytes;
        public const long DEFAULT_ACTIVE_REFRESH_INTERVAL_MS = DefaultActiveRefreshIntervalMs;
        public const long DEFAULT_IDLE_REFRESH_INTERVAL_MS = DefaultIdleRefreshIntervalMs;
        public const int DEFAULT_MAX_CONNECTIONS = DefaultMaxConnections;
        public const long DEFAULT_CONNECTION_MAX_IDLE_TIME_MS = DefaultConnectionMaxIdleTimeMs;
        public const long DEFAULT_CONNECTION_TIME_TO_LIVE_MS = DefaultConnectionTimeToLiveMs;
        public const long DEFAULT_CONNECTION_ACQUISITION_TIMEOUT_MS = DefaultConnectionAcquisitionTimeoutMs;
        public const long DEFAULT_CONNECTION_TIMEOUT_MS = DefaultConnectionTimeoutMs;
        public const long DEFAULT_HTTP_CLIENT_TIMEOUT_MS = DefaultHttpClientTimeoutMs;
        public const int DEFAULT_CONSECUTIVE_SERVER_ERROR_THRESHOLD = DefaultConsecutiveServerErrorThreshold;
        public const int DEFAULT_QUARANTINE_SUCCESS_THRESHOLD = DefaultQuarantineSuccessThreshold;
        public const long DEFAULT_DOWN_NODE_PROBE_PERIOD_MS = DefaultDownNodeProbePeriodMs;
        public const int DEFAULT_QUARANTINED_NODE_SAMPLING_INTERVAL = DefaultQuarantinedNodeSamplingInterval;
        public const long DEFAULT_SERVER_REQUEST_TIMEOUT_THRESHOLD_MS = DefaultServerRequestTimeoutThresholdMs;
        public const int RECOMMENDED_PARTITION_KEY_DISCOVERY_MAX_RETRIES = RecommendedPartitionKeyDiscoveryMaxRetries;
        public const long RECOMMENDED_PARTITION_KEY_DISCOVERY_INITIAL_DELAY_MS = RecommendedPartitionKeyDiscoveryInitialDelayMs;
        public const long RECOMMENDED_PARTITION_KEY_DISCOVERY_MAX_DELAY_MS = RecommendedPartitionKeyDiscoveryMaxDelayMs;
        public const long RECOMMENDED_PARTITION_KEY_DISCOVERY_COOLDOWN_MS = RecommendedPartitionKeyDiscoveryCooldownMs;
#pragma warning restore SA1310, IDE1006

        public static readonly IReadOnlyList<ResponseCompressionAlgorithm> DefaultResponseCompressionAlgorithms =
            NormalizeResponseCompressionAlgorithms(new[]
            {
                ResponseCompressionAlgorithm.Gzip,
                ResponseCompressionAlgorithm.Deflate,
            });

        public static readonly IReadOnlySet<string> BaseRequiredHeaders = CreateReadOnlyHeaderSet(new[]
        {
            "Host",
            "X-Amz-Target",
            "Content-Type",
            "Content-Length",
            "Accept-Encoding",
            "Connection",
        });

        public static readonly IReadOnlySet<string> UserAgentHeaders = CreateReadOnlyHeaderSet(new[]
        {
            "User-Agent",
        });

        public static readonly IReadOnlySet<string> CompressionHeaders = CreateReadOnlyHeaderSet(new[]
        {
            "Content-Encoding",
        });

        public static readonly IReadOnlySet<string> AuthenticationHeaders = CreateReadOnlyHeaderSet(new[]
        {
            "Authorization",
            "X-Amz-Date",
            "X-Amz-Api-Version",
            "X-Amz-Content-SHA256",
            "X-Amz-Security-Token",
        });

#pragma warning disable SA1310, IDE1006
        public static readonly IReadOnlySet<string> BASE_REQUIRED_HEADERS = BaseRequiredHeaders;
        public static readonly IReadOnlySet<string> USER_AGENT_HEADERS = UserAgentHeaders;
        public static readonly IReadOnlySet<string> COMPRESSION_HEADERS = CompressionHeaders;
        public static readonly IReadOnlySet<string> AUTHENTICATION_HEADERS = AuthenticationHeaders;
#pragma warning restore SA1310, IDE1006

        internal AlternatorConfig(
            List<string> seedHosts,
            string scheme,
            int port,
            RoutingScope routingScope,
            RequestCompressionAlgorithm compressionAlgorithm,
            int minCompressionSizeBytes,
            IEnumerable<ResponseCompressionAlgorithm> responseCompressionAlgorithms,
            bool optimizeHeaders,
            ISet<string>? headersWhitelist,
            bool headersWhitelistWasSet,
            Func<AlternatorConfig, IEnumerable<string>>? customOptimizeHeaders,
            bool userAgentEnabled,
            bool authenticationEnabled,
            KeyRouteAffinityConfig? keyRouteAffinityConfig,
            long activeRefreshIntervalMs,
            long idleRefreshIntervalMs,
            int maxConnections,
            long connectionMaxIdleTimeMs,
            long connectionTimeToLiveMs,
            long connectionAcquisitionTimeoutMs,
            long connectionTimeoutMs,
            long httpClientTimeoutMs,
            TlsConfig tlsConfig,
            NodeHealthStoreConfig nodeHealth)
        {
            this.SeedHosts = seedHosts.AsReadOnly();
            this.Scheme = scheme;
            this.Port = port;
            this.RoutingScope = routingScope;
            this.CompressionAlgorithm = compressionAlgorithm;
            this.MinCompressionSizeBytes = minCompressionSizeBytes >= 0 ? minCompressionSizeBytes : DefaultMinCompressionSizeBytes;
            this.ResponseCompressionAlgorithms = NormalizeResponseCompressionAlgorithms(responseCompressionAlgorithms);
            this.OptimizeHeaders = optimizeHeaders;
            this.UserAgentEnabled = userAgentEnabled;
            this.AuthenticationEnabled = authenticationEnabled;
            this.HeadersWhitelistWasSet = headersWhitelistWasSet;
            this.CustomOptimizeHeaders = customOptimizeHeaders;
            this.HeadersWhitelist = this.GetRequiredHeaders();
            this.KeyRouteAffinityConfig = keyRouteAffinityConfig;
            this.ActiveRefreshIntervalMs = activeRefreshIntervalMs > 0 ? activeRefreshIntervalMs : DefaultActiveRefreshIntervalMs;
            this.IdleRefreshIntervalMs = idleRefreshIntervalMs > 0 ? idleRefreshIntervalMs : DefaultIdleRefreshIntervalMs;
            this.MaxConnections = maxConnections;
            this.ConnectionMaxIdleTimeMs = connectionMaxIdleTimeMs;
            this.ConnectionTimeToLiveMs = connectionTimeToLiveMs;
            this.ConnectionAcquisitionTimeoutMs = connectionAcquisitionTimeoutMs;
            this.ConnectionTimeoutMs = connectionTimeoutMs;
            this.HttpClientTimeoutMs = httpClientTimeoutMs;
            this.TlsConfig = tlsConfig;
            this.NodeHealth = NodeHealthStoreConfig.Normalize(nodeHealth);
            this.HeadersWhitelist = this.CreateHeadersWhitelist(headersWhitelist, customOptimizeHeaders);
        }

        public IReadOnlyList<string> SeedHosts { get; }

        public string Scheme { get; }

        public int Port { get; }

        public RoutingScope RoutingScope { get; }

        public RequestCompressionAlgorithm CompressionAlgorithm { get; }

        public int MinCompressionSizeBytes { get; }

        public IReadOnlyList<ResponseCompressionAlgorithm> ResponseCompressionAlgorithms { get; }

        public bool OptimizeHeaders { get; }

        public IReadOnlySet<string> HeadersWhitelist { get; }

        public bool UserAgentEnabled { get; }

        public bool AuthenticationEnabled { get; }

        public KeyRouteAffinityConfig? KeyRouteAffinityConfig { get; }

        public long ActiveRefreshIntervalMs { get; }

        public long IdleRefreshIntervalMs { get; }

        public int MaxConnections { get; }

        public long ConnectionMaxIdleTimeMs { get; }

        public long ConnectionTimeToLiveMs { get; }

        public long ConnectionAcquisitionTimeoutMs { get; }

        public long ConnectionTimeoutMs { get; }

        public long HttpClientTimeoutMs { get; }

        public TlsConfig TlsConfig { get; }

        public NodeHealthStoreConfig NodeHealth { get; }

        public IReadOnlySet<string> RequiredHeaders => this.GetRequiredHeaders();

        internal bool HeadersWhitelistWasSet { get; }

        internal Func<AlternatorConfig, IEnumerable<string>>? CustomOptimizeHeaders { get; }

        public static AlternatorConfigBuilder Builder()
        {
            return new AlternatorConfigBuilder();
        }

#pragma warning disable SA1300, IDE1006
        public static AlternatorConfigBuilder builder()
        {
            return Builder();
        }
#pragma warning restore SA1300, IDE1006

        public IReadOnlySet<string> GetRequiredHeaders()
        {
            var required = new HashSet<string>(BaseRequiredHeaders, StringComparer.OrdinalIgnoreCase);
            if (this.CompressionAlgorithm.IsEnabled())
            {
                required.UnionWith(CompressionHeaders);
            }

            if (this.UserAgentEnabled)
            {
                required.UnionWith(UserAgentHeaders);
            }

            if (this.AuthenticationEnabled)
            {
                required.UnionWith(AuthenticationHeaders);
            }

            return CreateReadOnlyHeaderSet(required);
        }

#pragma warning disable SA1300, IDE1006
        public IReadOnlyList<string> getSeedHosts()
        {
            return this.SeedHosts;
        }

        public string getScheme()
        {
            return this.Scheme;
        }

        public int getPort()
        {
            return this.Port;
        }

        public RoutingScope getRoutingScope()
        {
            return this.RoutingScope;
        }

        public RequestCompressionAlgorithm getCompressionAlgorithm()
        {
            return this.CompressionAlgorithm;
        }

        public int getMinCompressionSizeBytes()
        {
            return this.MinCompressionSizeBytes;
        }

        public IReadOnlyList<ResponseCompressionAlgorithm> getResponseCompressionAlgorithms()
        {
            return this.ResponseCompressionAlgorithms;
        }

        public bool isOptimizeHeaders()
        {
            return this.OptimizeHeaders;
        }

        public IReadOnlySet<string> getHeadersWhitelist()
        {
            return this.HeadersWhitelist;
        }

        public bool isUserAgentEnabled()
        {
            return this.UserAgentEnabled;
        }

        public bool isAuthenticationEnabled()
        {
            return this.AuthenticationEnabled;
        }

        public TlsConfig getTlsConfig()
        {
            return this.TlsConfig;
        }

        public KeyRouteAffinityConfig? getKeyRouteAffinityConfig()
        {
            return this.KeyRouteAffinityConfig;
        }

        public long getActiveRefreshIntervalMs()
        {
            return this.ActiveRefreshIntervalMs;
        }

        public long getIdleRefreshIntervalMs()
        {
            return this.IdleRefreshIntervalMs;
        }

        public int getMaxConnections()
        {
            return this.MaxConnections;
        }

        public long getConnectionMaxIdleTimeMs()
        {
            return this.ConnectionMaxIdleTimeMs;
        }

        public long getConnectionTimeToLiveMs()
        {
            return this.ConnectionTimeToLiveMs;
        }

        public long getConnectionAcquisitionTimeoutMs()
        {
            return this.ConnectionAcquisitionTimeoutMs;
        }

        public long getConnectionTimeoutMs()
        {
            return this.ConnectionTimeoutMs;
        }

        public long getHttpClientTimeoutMs()
        {
            return this.HttpClientTimeoutMs;
        }

        public NodeHealthStoreConfig getNodeHealth()
        {
            return this.NodeHealth;
        }

        public IReadOnlySet<string> getRequiredHeaders()
        {
            return this.GetRequiredHeaders();
        }
#pragma warning restore SA1300, IDE1006

        internal static ReadOnlySet<string> CreateReadOnlyHeaderSet(IEnumerable<string> headers)
        {
            return new ReadOnlySet<string>(headers, StringComparer.OrdinalIgnoreCase);
        }

        internal static IReadOnlyList<ResponseCompressionAlgorithm> NormalizeResponseCompressionAlgorithms(
            IEnumerable<ResponseCompressionAlgorithm>? algorithms)
        {
            if (algorithms == null)
            {
                throw new ArgumentNullException(nameof(algorithms));
            }

            var normalized = new List<ResponseCompressionAlgorithm>();
            var seen = new HashSet<ResponseCompressionAlgorithm>();
            foreach (var algorithm in algorithms)
            {
                switch (algorithm)
                {
                    case ResponseCompressionAlgorithm.Gzip:
                    case ResponseCompressionAlgorithm.Deflate:
                        if (seen.Add(algorithm))
                        {
                            normalized.Add(algorithm);
                        }

                        break;
                    default:
                        throw new ArgumentException(
                            "Unsupported response compression algorithm: " + algorithm,
                            nameof(algorithms));
                }
            }

            return normalized.AsReadOnly();
        }

        internal AlternatorConfigBuilder CopyHeaderOptimizationTo(AlternatorConfigBuilder builder)
        {
            if (this.CustomOptimizeHeaders != null)
            {
                builder.WithCustomOptimizeHeaders(this.CustomOptimizeHeaders)
                    .WithOptimizeHeaders(this.OptimizeHeaders);
                return builder;
            }

            if (this.HeadersWhitelistWasSet)
            {
                builder.WithHeadersWhitelist(this.HeadersWhitelist);
            }

            return builder;
        }

        private IReadOnlySet<string> CreateHeadersWhitelist(
            ISet<string>? headersWhitelist,
            Func<AlternatorConfig, IEnumerable<string>>? customOptimizeHeaders)
        {
            if (headersWhitelist != null)
            {
                return CreateReadOnlyHeaderSet(headersWhitelist);
            }

            if (customOptimizeHeaders != null)
            {
                var headers = customOptimizeHeaders(this);
                if (headers == null)
                {
                    throw new ArgumentException("Custom header optimizer cannot return null.", nameof(customOptimizeHeaders));
                }

                var optimized = CreateReadOnlyHeaderSet(headers);
                this.ValidateRequiredHeaders(optimized, "Custom header optimizer is missing required headers: ");
                return optimized;
            }

            return this.GetRequiredHeaders();
        }

        private void ValidateRequiredHeaders(IEnumerable<string> headers, string messagePrefix)
        {
            var missing = new HashSet<string>(this.GetRequiredHeaders(), StringComparer.OrdinalIgnoreCase);
            missing.ExceptWith(headers);
            if (missing.Count != 0)
            {
                throw new ArgumentException(messagePrefix + string.Join(", ", missing));
            }
        }
    }
}
