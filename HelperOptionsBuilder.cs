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

    /// <summary>
    /// Builder for configuring Helper options using a fluent API.
    /// </summary>
    public class HelperOptionsBuilder
    {
        private readonly HelperOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="HelperOptionsBuilder"/> class.
        /// </summary>
        public HelperOptionsBuilder()
        {
            this.options = new HelperOptions();
        }

        /// <summary>
        /// Creates a new HelperOptionsBuilder instance.
        /// </summary>
        /// <returns>A new HelperOptionsBuilder.</returns>
        public static HelperOptionsBuilder Create()
        {
            return new HelperOptionsBuilder();
        }

        /// <summary>
        /// Sets the datacenter for rack and datacenter filtering.
        /// </summary>
        /// <param name="datacenter">The datacenter name.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithDatacenter(string datacenter)
        {
            this.options.Datacenter = datacenter ?? string.Empty;
            return this;
        }

        /// <summary>
        /// Sets the rack for rack and datacenter filtering.
        /// </summary>
        /// <param name="rack">The rack name.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithRack(string rack)
        {
            this.options.Rack = rack ?? string.Empty;
            return this;
        }

        /// <summary>
        /// Sets both datacenter and rack for filtering.
        /// </summary>
        /// <param name="datacenter">The datacenter name.</param>
        /// <param name="rack">The rack name.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithDatacenterAndRack(string datacenter, string rack)
        {
            this.options.Datacenter = datacenter ?? string.Empty;
            this.options.Rack = rack ?? string.Empty;
            return this;
        }

        public HelperOptionsBuilder WithRoutingScope(RoutingScope? routingScope)
        {
            this.options.RoutingScope = routingScope;
            return this;
        }

        /// <summary>
        /// Sets whether to validate the connection during initialization.
        /// </summary>
        /// <param name="validate">True to validate, false to skip validation.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithValidation(bool validate)
        {
            this.options.ValidateOnInitialization = validate;
            return this;
        }

        /// <summary>
        /// Disables validation during initialization.
        /// </summary>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithoutValidation()
        {
            this.options.ValidateOnInitialization = false;
            return this;
        }

        /// <summary>
        /// Sets whether to start live nodes monitoring immediately.
        /// </summary>
        /// <param name="startImmediately">True to start immediately, false to defer.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithImmediateStart(bool startImmediately)
        {
            this.options.StartImmediately = startImmediately;
            return this;
        }

        /// <summary>
        /// Defers the start of live nodes monitoring.
        /// </summary>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithDeferredStart()
        {
            this.options.StartImmediately = false;
            return this;
        }

        /// <summary>
        /// Sets the cancellation token for initialization operations.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithCancellationToken(CancellationToken cancellationToken)
        {
            this.options.CancellationToken = cancellationToken;
            return this;
        }

        public HelperOptionsBuilder WithActiveRefreshIntervalMs(long intervalMs)
        {
            if (intervalMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(intervalMs));
            }

            this.options.ActiveRefreshIntervalMs = intervalMs;
            return this;
        }

        public HelperOptionsBuilder WithIdleRefreshIntervalMs(long intervalMs)
        {
            if (intervalMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(intervalMs));
            }

            this.options.IdleRefreshIntervalMs = intervalMs;
            return this;
        }

        public HelperOptionsBuilder WithMaxConnections(int maxConnections)
        {
            if (maxConnections <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxConnections));
            }

            this.options.MaxConnections = maxConnections;
            return this;
        }

        public HelperOptionsBuilder WithMaxIdleHttpConnections(int maxIdleHttpConnections)
        {
            return this.WithMaxConnections(maxIdleHttpConnections);
        }

        public HelperOptionsBuilder WithMaxIdleHttpConnectionsPerHost(int maxIdleHttpConnectionsPerHost)
        {
            return this.WithMaxConnections(maxIdleHttpConnectionsPerHost);
        }

        public HelperOptionsBuilder WithConnectionMaxIdleTimeMs(long connectionMaxIdleTimeMs)
        {
            if (connectionMaxIdleTimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(connectionMaxIdleTimeMs));
            }

            this.options.ConnectionMaxIdleTimeMs = connectionMaxIdleTimeMs;
            return this;
        }

        public HelperOptionsBuilder WithIdleHttpConnectionTimeoutMs(long idleHttpConnectionTimeoutMs)
        {
            return this.WithConnectionMaxIdleTimeMs(idleHttpConnectionTimeoutMs);
        }

        public HelperOptionsBuilder WithConnectionTimeToLiveMs(long connectionTimeToLiveMs)
        {
            if (connectionTimeToLiveMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(connectionTimeToLiveMs));
            }

            this.options.ConnectionTimeToLiveMs = connectionTimeToLiveMs;
            return this;
        }

        public HelperOptionsBuilder WithConnectionAcquisitionTimeoutMs(long connectionAcquisitionTimeoutMs)
        {
            if (connectionAcquisitionTimeoutMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(connectionAcquisitionTimeoutMs));
            }

            this.options.ConnectionAcquisitionTimeoutMs = connectionAcquisitionTimeoutMs;
            return this;
        }

        public HelperOptionsBuilder WithConnectionTimeoutMs(long connectionTimeoutMs)
        {
            if (connectionTimeoutMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(connectionTimeoutMs));
            }

            this.options.ConnectionTimeoutMs = connectionTimeoutMs;
            this.options.HttpClientTimeoutMs = connectionTimeoutMs;
            return this;
        }

        public HelperOptionsBuilder WithHttpClientTimeoutMs(long httpClientTimeoutMs)
        {
            if (httpClientTimeoutMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(httpClientTimeoutMs));
            }

            this.options.HttpClientTimeoutMs = httpClientTimeoutMs;
            return this;
        }

        public HelperOptionsBuilder WithTlsConfig(TlsConfig tlsConfig)
        {
            this.options.TlsConfig = tlsConfig ?? TlsConfig.SystemDefault();
            return this;
        }

        public HelperOptionsBuilder WithCompressionAlgorithm(RequestCompressionAlgorithm algorithm)
        {
            this.options.CompressionAlgorithm = algorithm;
            return this;
        }

        public HelperOptionsBuilder WithMinCompressionSizeBytes(int minCompressionSizeBytes)
        {
            if (minCompressionSizeBytes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minCompressionSizeBytes));
            }

            this.options.MinCompressionSizeBytes = minCompressionSizeBytes;
            return this;
        }

        public HelperOptionsBuilder WithResponseCompression(params ResponseCompressionAlgorithm[] algorithms)
        {
            return this.WithResponseCompression((IEnumerable<ResponseCompressionAlgorithm>)algorithms);
        }

        public HelperOptionsBuilder WithResponseCompression(IEnumerable<ResponseCompressionAlgorithm> algorithms)
        {
            this.options.ResponseCompressionAlgorithms = AlternatorConfig.NormalizeResponseCompressionAlgorithms(algorithms);
            return this;
        }

        public HelperOptionsBuilder WithoutResponseCompression()
        {
            this.options.ResponseCompressionAlgorithms = Array.Empty<ResponseCompressionAlgorithm>();
            return this;
        }

        public HelperOptionsBuilder WithOptimizeHeaders(bool optimizeHeaders)
        {
            this.options.OptimizeHeaders = optimizeHeaders;
            return this;
        }

        public HelperOptionsBuilder WithHeadersWhitelist(IEnumerable<string> headers)
        {
            if (headers == null)
            {
                throw new ArgumentNullException(nameof(headers));
            }

            this.options.HeadersWhitelist = new HashSet<string>(headers, StringComparer.OrdinalIgnoreCase);
            this.options.CustomOptimizeHeaders = null;
            return this;
        }

        public HelperOptionsBuilder WithCustomOptimizeHeaders(Func<AlternatorConfig, IEnumerable<string>> customOptimizeHeaders)
        {
            this.options.CustomOptimizeHeaders = customOptimizeHeaders ?? throw new ArgumentNullException(nameof(customOptimizeHeaders));
            this.options.HeadersWhitelist = null;
            this.options.OptimizeHeaders = true;
            return this;
        }

        public HelperOptionsBuilder WithKeyRouteAffinity(KeyRouteAffinityConfig keyRouteAffinityConfig)
        {
            this.options.KeyRouteAffinityConfig = keyRouteAffinityConfig;
            return this;
        }

        public HelperOptionsBuilder WithKeyRouteAffinity(KeyRouteAffinity type)
        {
            this.options.KeyRouteAffinityConfig = KeyRouteAffinityConfig.Of(type);
            return this;
        }

        public HelperOptionsBuilder WithNodeHealth(NodeHealthStoreConfig? config)
        {
            this.options.NodeHealth = NodeHealthStoreConfig.Normalize(config);
            return this;
        }

        /// <summary>
        /// Sets the initial nodes, schema and port for connecting to ScyllaDB Alternator from provided Uri.
        /// </summary>
        /// <param name="uri">Uri of the single initial node.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithInitialNodeUri(Uri uri)
        {
            if (uri == null)
            {
                throw new ArgumentNullException(nameof(uri));
            }

            this.options.InitialNodes = new List<string> { uri.Host };
            this.options.Port = uri.Port;
            this.options.Schema = uri.Scheme;
            return this;
        }

        /// <summary>
        /// Sets the initial nodes, schema and port for connecting to ScyllaDB Alternator from provided Uri.
        /// </summary>
        /// <param name="uri">Uri string of the single initial node.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithInitialNodeUri(string uri)
        {
            if (string.IsNullOrWhiteSpace(uri))
            {
                throw new ArgumentException("Uri cannot be null or empty.", nameof(uri));
            }

            return this.WithInitialNodeUri(new Uri(uri));
        }

        /// <summary>
        /// Sets the initial nodes for connecting to ScyllaDB Alternator.
        /// </summary>
        /// <param name="initialNodes">The list of initial node hostnames or IPs.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithInitialNodes(List<string> initialNodes)
        {
            this.options.InitialNodes = initialNodes ?? throw new ArgumentNullException(nameof(initialNodes));
            return this;
        }

        /// <summary>
        /// Sets the initial nodes for connecting to ScyllaDB Alternator.
        /// </summary>
        /// <param name="initialNodes">The array of initial node hostnames or IPs.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithInitialNodes(params string[] initialNodes)
        {
            if (initialNodes == null)
            {
                throw new ArgumentNullException(nameof(initialNodes));
            }

            this.options.InitialNodes = new List<string>(initialNodes);
            return this;
        }

        /// <summary>
        /// Adds an initial node to the list of nodes for connecting to ScyllaDB Alternator.
        /// </summary>
        /// <param name="node">The node hostname or IP to add.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder AddInitialNode(string node)
        {
            if (string.IsNullOrWhiteSpace(node))
            {
                throw new ArgumentException("Node cannot be null or empty.", nameof(node));
            }

            this.options.InitialNodes.Add(node);
            return this;
        }

        /// <summary>
        /// Sets the schema (protocol) for connecting to ScyllaDB Alternator.
        /// </summary>
        /// <param name="schema">The schema (http or https).</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithSchema(string schema)
        {
            this.options.Schema = schema ?? throw new ArgumentNullException(nameof(schema));
            return this;
        }

        /// <summary>
        /// Sets the port for connecting to ScyllaDB Alternator.
        /// </summary>
        /// <param name="port">The port number.</param>
        /// <returns>The builder instance for method chaining.</returns>
        public HelperOptionsBuilder WithPort(int port)
        {
            this.options.Port = port;
            return this;
        }

        /// <summary>
        /// Builds the HelperOptions instance.
        /// </summary>
        /// <returns>The configured HelperOptions.</returns>
        /// <exception cref="InvalidOperationException">Thrown when required properties are not set.</exception>
        public HelperOptions Build()
        {
            if (this.options.InitialNodes == null || this.options.InitialNodes.Count == 0)
            {
                throw new InvalidOperationException("Either InitialNodes must be set before building HelperOptions.");
            }

            return this.options;
        }
    }
}
