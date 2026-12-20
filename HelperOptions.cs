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
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using ScyllaDB.Alternator.KeyRouting;
    using ScyllaDB.Alternator.Routing;

    /// <summary>
    /// Configuration options for the Helper class.
    /// </summary>
    public class HelperOptions
    {
        /// <summary>
        /// Gets or sets the schema (protocol) for connecting to ScyllaDB Alternator.
        /// </summary>
        public string Schema { get; set; } = "http";

        /// <summary>
        /// Gets or sets the initial nodes for connecting to ScyllaDB Alternator.
        /// </summary>
        public List<string> InitialNodes { get; set; } = new List<string>();

        /// <summary>
        /// Gets or sets the port for connecting to ScyllaDB Alternator.
        /// </summary>
        public int Port { get; set; } = 8000;

        /// <summary>
        /// Gets or sets the datacenter name for rack and datacenter filtering.
        /// </summary>
        public string Datacenter { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the rack name for rack and datacenter filtering.
        /// </summary>
        public string Rack { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether to validate the connection during initialization.
        /// Default is true.
        /// </summary>
        public bool ValidateOnInitialization { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether to start the live nodes monitoring immediately.
        /// Default is true.
        /// </summary>
        public bool StartImmediately { get; set; } = true;

        /// <summary>
        /// Gets or sets the cancellation token for initialization operations.
        /// </summary>
        public CancellationToken CancellationToken { get; set; } = CancellationToken.None;

        public RoutingScope? RoutingScope { get; set; }

        public long ActiveRefreshIntervalMs { get; set; } = AlternatorConfig.DefaultActiveRefreshIntervalMs;

        public long IdleRefreshIntervalMs { get; set; } = AlternatorConfig.DefaultIdleRefreshIntervalMs;

        public int MaxConnections { get; set; } = AlternatorConfig.DefaultMaxConnections;

        public long ConnectionMaxIdleTimeMs { get; set; } = AlternatorConfig.DefaultConnectionMaxIdleTimeMs;

        public long ConnectionTimeToLiveMs { get; set; } = AlternatorConfig.DefaultConnectionTimeToLiveMs;

        public long ConnectionAcquisitionTimeoutMs { get; set; } = AlternatorConfig.DefaultConnectionAcquisitionTimeoutMs;

        public long ConnectionTimeoutMs { get; set; } = AlternatorConfig.DefaultConnectionTimeoutMs;

        public long HttpClientTimeoutMs { get; set; } = AlternatorConfig.DefaultHttpClientTimeoutMs;

        public TlsConfig TlsConfig { get; set; } = TlsConfig.SystemDefault();

        public RequestCompressionAlgorithm CompressionAlgorithm { get; set; } = RequestCompressionAlgorithm.None;

        public int MinCompressionSizeBytes { get; set; } = AlternatorConfig.DefaultMinCompressionSizeBytes;

        public IReadOnlyList<ResponseCompressionAlgorithm> ResponseCompressionAlgorithms { get; set; } =
            AlternatorConfig.DefaultResponseCompressionAlgorithms;

        public bool OptimizeHeaders { get; set; }

        public ISet<string>? HeadersWhitelist { get; set; }

        public Func<AlternatorConfig, IEnumerable<string>>? CustomOptimizeHeaders { get; set; }

        public bool AuthenticationEnabled { get; set; } = true;

        public KeyRouteAffinityConfig? KeyRouteAffinityConfig { get; set; }

        public NodeHealthStoreConfig NodeHealth { get; set; } = new NodeHealthStoreConfig();

        internal AlternatorConfig ToAlternatorConfig()
        {
            var builder = AlternatorConfig.Builder()
                .WithSeedHosts(this.InitialNodes)
                .WithScheme(this.Schema)
                .WithPort(this.Port)
                .WithCompressionAlgorithm(this.CompressionAlgorithm)
                .WithMinCompressionSizeBytes(this.MinCompressionSizeBytes)
                .WithResponseCompression(this.ResponseCompressionAlgorithms)
                .WithOptimizeHeaders(this.OptimizeHeaders)
                .WithAuthenticationEnabled(this.AuthenticationEnabled)
                .WithKeyRouteAffinity(this.KeyRouteAffinityConfig)
                .WithActiveRefreshIntervalMs(this.ActiveRefreshIntervalMs)
                .WithIdleRefreshIntervalMs(this.IdleRefreshIntervalMs)
                .WithMaxConnections(this.MaxConnections)
                .WithConnectionMaxIdleTimeMs(this.ConnectionMaxIdleTimeMs)
                .WithConnectionTimeToLiveMs(this.ConnectionTimeToLiveMs)
                .WithConnectionAcquisitionTimeoutMs(this.ConnectionAcquisitionTimeoutMs)
                .WithConnectionTimeoutMs(this.ConnectionTimeoutMs)
                .WithHttpClientTimeoutMs(this.HttpClientTimeoutMs)
                .WithTlsConfig(this.TlsConfig)
                .WithNodeHealth(this.NodeHealth);

            if (this.CustomOptimizeHeaders != null)
            {
                builder.WithCustomOptimizeHeaders(this.CustomOptimizeHeaders)
                    .WithOptimizeHeaders(this.OptimizeHeaders);
            }
            else if (this.HeadersWhitelist != null)
            {
                builder.WithHeadersWhitelist(this.HeadersWhitelist);
            }

            if (this.RoutingScope != null)
            {
                builder.WithRoutingScope(this.RoutingScope);
            }
            else if (!string.IsNullOrEmpty(this.Datacenter) && !string.IsNullOrEmpty(this.Rack))
            {
                builder.WithRoutingScope(RackScope.Of(
                    this.Datacenter,
                    this.Rack,
                    DatacenterScope.Of(this.Datacenter, ClusterScope.Create())));
            }
            else if (!string.IsNullOrEmpty(this.Datacenter))
            {
                builder.WithRoutingScope(DatacenterScope.Of(this.Datacenter, ClusterScope.Create()));
            }

            return builder.Build();
        }
    }
}
