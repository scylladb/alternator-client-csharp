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
    using System.IO.Compression;
    using System.Net;
    using System.Net.Security;
    using System.Net.Sockets;
    using System.Security.Authentication;
    using System.Security.Cryptography;
    using System.Security.Cryptography.X509Certificates;
    using System.Text;
    using Amazon.DynamoDBv2;
    using Amazon.DynamoDBv2.Model;
    using Amazon.Runtime;
    using Amazon.Runtime.Internal;
    using ScyllaDB.Alternator.Routing;

    [TestFixture]
    [Category("Unit")]
    public class RequestPipelineUnitTests
    {
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public async Task HttpHandlersRejectUntrustedCertificatesByDefaultTest(bool useSocketsHandler, bool trustAll)
        {
            var builder = AlternatorConfig.builder();
            if (trustAll)
            {
                builder.withTlsConfig(TlsConfig.TrustAll());
            }

            var config = builder.build();
            using var certificate = CreateSelfSignedCertificate("CN=localhost", false);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var serverTask = Task.Run(async () =>
            {
                try
                {
                    using var connection = await listener.AcceptTcpClientAsync(cancellation.Token);
                    using var stream = new SslStream(connection.GetStream());
                    await stream.AuthenticateAsServerAsync(
                        new SslServerAuthenticationOptions { ServerCertificate = certificate },
                        cancellation.Token);
                    var buffer = new byte[4096];
                    if (await stream.ReadAsync(buffer, cancellation.Token) > 0)
                    {
                        await stream.WriteAsync(
                            Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"),
                            cancellation.Token);
                    }
                }
                catch (AuthenticationException) when (!trustAll)
                {
                }
                catch (IOException) when (!trustAll)
                {
                }
            });

            using HttpMessageHandler handler = useSocketsHandler
                ? CreateAlternatorSocketsHttpHandler(config, value => value.UseProxy = false)
                : CreateAlternatorHttpClientHandler(config.getTlsConfig(), 10, value => value.UseProxy = false);
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            var endpoint = $"https://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            try
            {
                if (trustAll)
                {
                    using var response = await client.GetAsync(endpoint);
                    Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                }
                else
                {
                    var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(endpoint));
                    Assert.That(exception!.InnerException, Is.InstanceOf<AuthenticationException>());
                }
            }
            finally
            {
                await cancellation.CancelAsync();
                try
                {
                    await serverTask;
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                }
            }
        }

        [Test]
        public void AlternatorHttpClientFactoryAppliesClientCertificateToHandlersTest()
        {
            var (directory, certificatePath, privateKeyPath) = CreateTemporaryClientCertificateFiles();
            try
            {
                var tlsConfig = TlsConfig.builder()
                    .withClientCertificate(certificatePath, privateKeyPath)
                    .build();

                using var httpClientHandler = CreateAlternatorHttpClientHandler(tlsConfig, 10, _ => { });
                Assert.That(httpClientHandler.ClientCertificateOptions, Is.EqualTo(ClientCertificateOption.Manual));
                Assert.That(httpClientHandler.ClientCertificates, Has.Count.EqualTo(1));
                var httpClientCertificate = (X509Certificate2)httpClientHandler.ClientCertificates[0];
                Assert.That(httpClientCertificate.HasPrivateKey, Is.True);

                var alternatorConfig = AlternatorConfig.builder()
                    .withTlsConfig(tlsConfig)
                    .build();
                using var socketsHttpHandler = CreateAlternatorSocketsHttpHandler(alternatorConfig, _ => { });
                Assert.That(socketsHttpHandler.SslOptions.ClientCertificates, Is.Not.Null);
                Assert.That(socketsHttpHandler.SslOptions.ClientCertificates, Has.Count.EqualTo(1));
                var socketsClientCertificate = (X509Certificate2)socketsHttpHandler.SslOptions.ClientCertificates![0];
                Assert.That(socketsClientCertificate.HasPrivateKey, Is.True);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void AlternatorHttpClientFactoryAppliesPreloadedClientCertificateToHandlersTest()
        {
            using var certificate = CreateSelfSignedCertificate("CN=alternator-client-test", true);
            var tlsConfig = TlsConfig.builder()
                .withClientCertificate(certificate)
                .build();

            using var httpClientHandler = CreateAlternatorHttpClientHandler(tlsConfig, 10, _ => { });
            Assert.That(httpClientHandler.ClientCertificateOptions, Is.EqualTo(ClientCertificateOption.Manual));
            Assert.That(httpClientHandler.ClientCertificates, Has.Count.EqualTo(1));
            Assert.That(((X509Certificate2)httpClientHandler.ClientCertificates[0]).HasPrivateKey, Is.True);

            var alternatorConfig = AlternatorConfig.builder()
                .withTlsConfig(tlsConfig)
                .build();
            using var socketsHttpHandler = CreateAlternatorSocketsHttpHandler(alternatorConfig, _ => { });
            Assert.That(socketsHttpHandler.SslOptions.ClientCertificates, Is.Not.Null);
            Assert.That(socketsHttpHandler.SslOptions.ClientCertificates, Has.Count.EqualTo(1));
            Assert.That(((X509Certificate2)socketsHttpHandler.SslOptions.ClientCertificates![0]).HasPrivateKey, Is.True);
        }

        [TestCase("PEM")]
        [TestCase("DER")]
        [TestCase("PKCS12")]
        public void AlternatorHttpClientFactoryAcceptsCustomCaCertificateFileTest(string format)
        {
            using var caCertificate = CreateSelfSignedCertificate("CN=alternator-ca-test", true);
            using var serverCertificate = CreateIssuedCertificate("CN=alternator-server-test", caCertificate);
            using var chain = new X509Chain();
            var directory = Directory.CreateTempSubdirectory("alternator-ca-cert-").FullName;
            try
            {
                var caPath = Path.Combine(directory, "ca.crt");
                if (format == "PEM")
                {
                    File.WriteAllText(caPath, caCertificate.ExportCertificatePem());
                }
                else
                {
                    var contentType = format == "PKCS12" ? X509ContentType.Pkcs12 : X509ContentType.Cert;
                    File.WriteAllBytes(caPath, caCertificate.Export(contentType));
                }

                var tlsConfig = TlsConfig.builder()
                    .withTrustSystemCaCerts(false)
                    .withCaCertPath(caPath)
                    .build();

                var accepted = InvokeValidateCertificate(
                    tlsConfig,
                    serverCertificate,
                    chain,
                    SslPolicyErrors.RemoteCertificateChainErrors);

                Assert.That(accepted, Is.True);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void AlternatorHttpClientFactoryAcceptsPreloadedCustomCaCertificateTest()
        {
            using var caCertificate = CreateSelfSignedCertificate("CN=alternator-ca-test", true);
            using var serverCertificate = CreateIssuedCertificate("CN=alternator-server-test", caCertificate);
            using var chain = new X509Chain();
            var tlsConfig = TlsConfig.builder()
                .withTrustSystemCaCerts(false)
                .withCaCertificate(caCertificate)
                .build();

            var accepted = InvokeValidateCertificate(
                tlsConfig,
                serverCertificate,
                chain,
                SslPolicyErrors.RemoteCertificateChainErrors);

            Assert.That(accepted, Is.True);
        }

        [Test]
        public void AlternatorHttpClientFactoryUsesCustomCertificateValidationCallbackTest()
        {
            var callbackCalled = false;
            using var certificate = CreateSelfSignedCertificate("CN=alternator-callback-test", true);
            using var chain = new X509Chain();
            var tlsConfig = TlsConfig.builder()
                .withTrustSystemCaCerts(false)
                .withCertificateValidationCallback((_, callbackCertificate, _, sslPolicyErrors) =>
                {
                    callbackCalled = ReferenceEquals(certificate, callbackCertificate)
                        && sslPolicyErrors == SslPolicyErrors.RemoteCertificateChainErrors;
                    return true;
                })
                .build();

            var accepted = InvokeValidateCertificate(
                tlsConfig,
                certificate,
                chain,
                SslPolicyErrors.RemoteCertificateChainErrors);

            Assert.That(accepted, Is.True);
            Assert.That(callbackCalled, Is.True);
        }

        [Test]
        public void AlternatorHttpClientFactoryAppliesTlsSessionResumptionSettingTest()
        {
            var defaultConfig = AlternatorConfig.builder()
                .withTlsConfig(TlsConfig.systemDefault())
                .build();
            using var defaultHandler = CreateAlternatorSocketsHttpHandler(defaultConfig, _ => { });
            Assert.That(defaultHandler.SslOptions.AllowTlsResume, Is.True);

            var disabledTlsConfig = TlsConfig.builder()
                .withTlsSessionResumption(false)
                .build();
            var disabledConfig = AlternatorConfig.builder()
                .withTlsConfig(disabledTlsConfig)
                .build();
            using var disabledHandler = CreateAlternatorSocketsHttpHandler(disabledConfig, _ => { });
            Assert.That(disabledHandler.SslOptions.AllowTlsResume, Is.False);

            var exception = Assert.Throws<NotSupportedException>(new Action(() =>
                CreateAlternatorHttpClientHandler(disabledTlsConfig, 10, _ => { })));
            Assert.That(exception!.Message, Does.Contain("SocketsHttpHandler"));
        }

        [Test]
        public void AlternatorHttpClientFactoryAppliesConnectionTuningToSocketsHandlerTest()
        {
            var config = AlternatorConfig.builder()
                .withMaxIdleHttpConnectionsPerHost(82)
                .withIdleHttpConnectionTimeoutMs(83000)
                .withConnectionTimeToLiveMs(84000)
                .withConnectionTimeoutMs(85000)
                .withHttpClientTimeoutMs(86000)
                .build();

            using var handler = CreateAlternatorSocketsHttpHandler(config, _ => { });

            Assert.That(handler.MaxConnectionsPerServer, Is.EqualTo(82));
            Assert.That(handler.PooledConnectionIdleTimeout, Is.EqualTo(TimeSpan.FromMilliseconds(83000)));
            Assert.That(handler.PooledConnectionLifetime, Is.EqualTo(TimeSpan.FromMilliseconds(84000)));
            Assert.That(handler.ConnectTimeout, Is.EqualTo(TimeSpan.FromMilliseconds(85000)));
        }

        [Test]
        public async Task DiscoveryPollingReusesConnectionAfterRepeatedNonSuccessResponsesTest()
        {
            using var server = new CountingKeepAliveHttpServer(new[]
            {
                new TestHttpResponse(HttpStatusCode.InternalServerError, "{\"error\":\"temporary\"}"),
                new TestHttpResponse(HttpStatusCode.ServiceUnavailable, "{\"error\":\"busy\"}"),
                new TestHttpResponse(HttpStatusCode.OK, "[\"127.0.0.1\"]"),
            });
            var config = AlternatorConfig.builder()
                .withSeedNode(server.BaseUri)
                .withRoutingScope(ClusterScope.create())
                .build();
            var liveNodes = new AlternatorLiveNodes(config);

            InvokeUpdateLiveNodes(liveNodes);
            InvokeUpdateLiveNodes(liveNodes);
            InvokeUpdateLiveNodes(liveNodes);
            await server.WaitAsync().ConfigureAwait(false);

            Assert.That(server.RequestCount, Is.EqualTo(3));
            Assert.That(server.AcceptCount, Is.EqualTo(1));
            Assert.That(liveNodes.getLiveNodes(), Is.EqualTo(new[] { server.BaseUri }));
        }

        [Test]
        public async Task DynamoDbClientReusesConnectionAfterRepeatedNonSuccessResponsesTest()
        {
            using var server = new CountingKeepAliveHttpServer(new[]
            {
                new TestHttpResponse(HttpStatusCode.BadRequest, "{\"__type\":\"ValidationException\",\"message\":\"bad\"}"),
                new TestHttpResponse(HttpStatusCode.BadRequest, "{\"__type\":\"ValidationException\",\"message\":\"bad again\"}"),
                new TestHttpResponse(HttpStatusCode.OK, "{\"TableNames\":[]}"),
            });
            using var client = AlternatorDynamoDBClient.builder()
                .endpointOverride(server.BaseUri.ToString())
                .withMaxConnections(1)
                .ConfigureAws(config =>
                {
                    config.MaxErrorRetry = 0;
                    config.Timeout = TimeSpan.FromSeconds(5);
                })
                .WithoutValidation()
                .WithDeferredStart()
                .build();

            await Assert.ThrowsAsync<AmazonDynamoDBException>(new Func<Task>(() => client.ListTablesAsync()));
            await Assert.ThrowsAsync<AmazonDynamoDBException>(new Func<Task>(() => client.ListTablesAsync()));
            var result = await client.ListTablesAsync().ConfigureAwait(false);

            await server.WaitAsync().ConfigureAwait(false);

            Assert.That(result.TableNames, Is.Empty);
            Assert.That(server.RequestCount, Is.EqualTo(3));
            Assert.That(server.AcceptCount, Is.EqualTo(1));
        }

        [Test]
        public void AlternatorHttpClientFactoryRejectsSystemTrustedCertificateWithHostnameMismatchTest()
        {
            using var certificate = LoadSystemTrustedCertificate();
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            Assert.That(chain.Build(certificate), Is.True);
            var caPath = Path.GetTempFileName();
            try
            {
                File.WriteAllText(caPath, certificate.ExportCertificatePem());
                var tlsConfig = TlsConfig.builder()
                    .withCaCertPath(caPath)
                    .build();

                var accepted = InvokeValidateCertificate(
                    tlsConfig,
                    certificate,
                    chain,
                    SslPolicyErrors.RemoteCertificateNameMismatch);

                Assert.That(accepted, Is.False);
            }
            finally
            {
                File.Delete(caPath);
            }
        }

        [Test]
        public async Task ResponseCompressionHttpMessageHandlerDecodesGzipResponsesTest()
        {
            var responseBody = "{\"ok\":true}";
            var compressedBody = Compress(responseBody, ResponseCompressionAlgorithm.Gzip);
            var innerHandler = new CapturingHttpMessageHandler(_ => CreateCompressedResponse(
                compressedBody,
                "gzip"));
            using var handler = new ResponseCompressionHttpMessageHandler(
                innerHandler,
                AlternatorConfig.DefaultResponseCompressionAlgorithms);
            using var client = new HttpClient(handler);

            using var response = await client.GetAsync("http://127.0.0.1/");
            var body = await response.Content.ReadAsStringAsync();

            Assert.That(innerHandler.Request, Is.Not.Null);
            Assert.That(
                string.Join(", ", innerHandler.Request!.Headers.GetValues("Accept-Encoding")),
                Is.EqualTo("gzip, deflate"));
            Assert.That(body, Is.EqualTo(responseBody));
            Assert.That(response.Content.Headers.ContentEncoding, Is.Empty);
        }

        [Test]
        public async Task ResponseCompressionHttpMessageHandlerDecodesDeflateResponsesTest()
        {
            var responseBody = "{\"ok\":true}";
            var compressedBody = Compress(responseBody, ResponseCompressionAlgorithm.Deflate);
            var innerHandler = new CapturingHttpMessageHandler(_ => CreateCompressedResponse(
                compressedBody,
                "deflate"));
            using var handler = new ResponseCompressionHttpMessageHandler(
                innerHandler,
                AlternatorConfig.DefaultResponseCompressionAlgorithms);
            using var client = new HttpClient(handler);

            using var response = await client.GetAsync("http://127.0.0.1/");
            var body = await response.Content.ReadAsStringAsync();

            Assert.That(body, Is.EqualTo(responseBody));
            Assert.That(response.Content.Headers.ContentEncoding, Is.Empty);
        }

        [Test]
        public async Task ResponseCompressionHttpMessageHandlerCanBeDisabledTest()
        {
            var innerHandler = new CapturingHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("plain"),
            });
            using var handler = new ResponseCompressionHttpMessageHandler(
                innerHandler,
                Array.Empty<ResponseCompressionAlgorithm>());
            using var client = new HttpClient(handler);

            using var response = await client.GetAsync("http://127.0.0.1/");
            var body = await response.Content.ReadAsStringAsync();

            Assert.That(innerHandler.Request, Is.Not.Null);
            Assert.That(innerHandler.Request!.Headers.Contains("Accept-Encoding"), Is.False);
            Assert.That(body, Is.EqualTo("plain"));
        }

        [Test]
        public async Task ResponseCompressionHttpMessageHandlerPassesUnsupportedEncodingsThroughTest()
        {
            var originalBody = System.Text.Encoding.UTF8.GetBytes("encoded");
            var innerHandler = new CapturingHttpMessageHandler(_ => CreateCompressedResponse(
                originalBody,
                "br"));
            using var handler = new ResponseCompressionHttpMessageHandler(
                innerHandler,
                AlternatorConfig.DefaultResponseCompressionAlgorithms);
            using var client = new HttpClient(handler);

            using var response = await client.GetAsync("http://127.0.0.1/");
            var body = await response.Content.ReadAsByteArrayAsync();

            Assert.That(body, Is.EqualTo(originalBody));
            Assert.That(response.Content.Headers.ContentEncoding, Is.EqualTo(new[] { "br" }));
        }

        [Test]
        public async Task HeadersFilteringHttpMessageHandlerFiltersHeadersTest()
        {
            var innerHandler = new CapturingHttpMessageHandler();
            using var handler = new HeadersFilteringHttpMessageHandler(
                innerHandler,
                new[] { "x-keep", "content-type" });
            using var client = new HttpClient(handler);
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1/");
            request.Headers.Add("X-Keep", "1");
            request.Headers.Add("X-Drop", "2");
            request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            request.Content.Headers.Add("X-Drop-Content", "3");

            using var response = await client.SendAsync(request);

            Assert.That(response.IsSuccessStatusCode, Is.True);
            Assert.That(innerHandler.Request, Is.Not.Null);
            Assert.That(innerHandler.Request!.Headers.Contains("X-Keep"), Is.True);
            Assert.That(innerHandler.Request.Headers.Contains("X-Drop"), Is.False);
            Assert.That(innerHandler.Request.Content!.Headers.Contains("Content-Type"), Is.True);
            Assert.That(innerHandler.Request.Content.Headers.Contains("X-Drop-Content"), Is.False);

            using var emptyHandler = new HeadersFilteringHttpMessageHandler(new CapturingHttpMessageHandler(), null);
            using var emptyClient = new HttpClient(emptyHandler);
            using var emptyRequest = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/");
            emptyRequest.Headers.Add("X-Drop", "1");

            using var emptyResponse = await emptyClient.SendAsync(emptyRequest);

            Assert.That(emptyResponse.IsSuccessStatusCode, Is.True);
            Assert.That(emptyRequest.Headers.Contains("X-Drop"), Is.False);
        }

        [Test]
        public async Task HeadersFilteringHttpMessageHandlerMatchesJavaWrapperSemanticsTest()
        {
            var innerHandler = new CapturingHttpMessageHandler();
            using var handler = new HeadersFilteringHttpMessageHandler(
                innerHandler,
                new[] { "Host", "Authorization", "Accept-Encoding" });
            using var client = new HttpClient(handler);
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:8080/path?query=value");
            request.Headers.Host = "127.0.0.1:8080";
            request.Headers.TryAddWithoutValidation("Authorization", "AWS4-HMAC-SHA256...");
            request.Headers.TryAddWithoutValidation("Accept-Encoding", new[] { "gzip", "deflate" });
            request.Headers.TryAddWithoutValidation("User-Agent", "aws-sdk-dotnet/4.x");
            request.Headers.TryAddWithoutValidation("X-Amz-Sdk-Invocation-Id", "some-id");

            using var response = await client.SendAsync(request);

            Assert.That(response.IsSuccessStatusCode, Is.True);
            Assert.That(innerHandler.Request, Is.Not.Null);
            Assert.That(innerHandler.Request!.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(innerHandler.Request.RequestUri, Is.EqualTo(new Uri("http://127.0.0.1:8080/path?query=value")));
            Assert.That(innerHandler.Request.Headers.Host, Is.EqualTo("127.0.0.1:8080"));
            Assert.That(innerHandler.Request.Headers.Contains("Authorization"), Is.True);
            Assert.That(innerHandler.Request.Headers.GetValues("Accept-Encoding"), Is.EquivalentTo(new[] { "gzip", "deflate" }));
            Assert.That(innerHandler.Request.Headers.Contains("User-Agent"), Is.False);
            Assert.That(innerHandler.Request.Headers.Contains("X-Amz-Sdk-Invocation-Id"), Is.False);
        }

        [Test]
        public async Task HeadersFilteringHttpMessageHandlerPreservesRequiredHeadersAndDelegatesDisposeTest()
        {
            var config = AlternatorConfig.builder()
                .authenticationEnabled(true)
                .build();
            var innerHandler = new CapturingHttpMessageHandler();
            var handler = new HeadersFilteringHttpMessageHandler(innerHandler, config.RequiredHeaders);
            using (var client = new HttpClient(handler))
            using (var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:8080/"))
            {
                request.Headers.Host = "127.0.0.1:8080";
                request.Headers.TryAddWithoutValidation("X-Amz-Target", "DynamoDB_20120810.GetItem");
                request.Headers.TryAddWithoutValidation("Authorization", "AWS4-HMAC-SHA256...");
                request.Headers.TryAddWithoutValidation("X-Amz-Date", "20240101T000000Z");
                request.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");
                request.Headers.TryAddWithoutValidation("User-Agent", "scylladb-alternator-client-csharp/test");
                request.Headers.TryAddWithoutValidation("amz-sdk-request", "attempt=1");
                request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

                using var response = await client.SendAsync(request);

                Assert.That(response.IsSuccessStatusCode, Is.True);
                Assert.That(innerHandler.Request, Is.Not.Null);
                Assert.That(innerHandler.Request!.Headers.Contains("Host"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("X-Amz-Target"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("Authorization"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("X-Amz-Date"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("Accept-Encoding"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("User-Agent"), Is.True);
                Assert.That(innerHandler.Request.Content!.Headers.Contains("Content-Type"), Is.True);
                Assert.That(innerHandler.Request.Headers.Contains("amz-sdk-request"), Is.False);
            }

            Assert.That(innerHandler.Disposed, Is.True);
        }

        [TestCase(false, 0)]
        [TestCase(true, 0)]
        [TestCase(false, 1)]
        [TestCase(true, 1)]
        [TestCase(false, 2)]
        [TestCase(true, 2)]
        public async Task OptimizedAuthenticatedRequestsPreserveSignedHeadersTest(bool sessionCredentials, int whitelistMode)
        {
            using var server = new CountingKeepAliveHttpServer(new[]
            {
                new TestHttpResponse(HttpStatusCode.OK, "{\"TableNames\":[]}"),
            });
            AWSCredentials credentials = sessionCredentials
                ? new SessionAWSCredentials("test-access-key", "test-secret-key", "test-session-token")
                : new BasicAWSCredentials("test-access-key", "test-secret-key");
            var builder = AlternatorDynamoDBClient.builder()
                .endpointOverride(server.BaseUri.ToString())
                .credentialsProvider(credentials)
                .withOptimizeHeaders(true)
                .ConfigureAws(config =>
                {
                    config.MaxErrorRetry = 0;
                    config.Timeout = TimeSpan.FromSeconds(5);
                })
                .WithoutValidation()
                .WithDeferredStart();
            if (whitelistMode == 1)
            {
                builder.withHeadersWhitelist(AlternatorConfig.builder().authenticationEnabled(true).getRequiredHeaders());
            }
            else if (whitelistMode == 2)
            {
                builder.withCustomOptimizeHeaders(config => config.getRequiredHeaders());
            }

            using var client = builder.build();
            var response = await client.ListTablesAsync().ConfigureAwait(false);
            await server.WaitAsync().ConfigureAwait(false);

            Assert.That(response.TableNames, Is.Empty);
            Assert.That(server.LastRequestHeaders, Is.Not.Null);
            var headers = server.LastRequestHeaders!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
                .Skip(1)
                .ToDictionary(
                    line => line[..line.IndexOf(':')],
                    line => line[(line.IndexOf(':') + 1)..].Trim(),
                    StringComparer.OrdinalIgnoreCase);
            var signedHeaders = headers["Authorization"].Split("SignedHeaders=")[1].Split(',')[0].Split(';');

            Assert.That(signedHeaders.Where(header => !headers.ContainsKey(header)), Is.Empty);
            Assert.That(headers.ContainsKey("X-Amz-Api-Version"), Is.True);
            Assert.That(headers.ContainsKey("X-Amz-Content-SHA256"), Is.True);
            Assert.That(headers.ContainsKey("X-Amz-Security-Token"), Is.EqualTo(sessionCredentials));
            Assert.That(headers.ContainsKey("amz-sdk-invocation-id"), Is.False);
            if (sessionCredentials)
            {
                Assert.That(headers["X-Amz-Security-Token"], Is.EqualTo("test-session-token"));
            }
        }

        [Test]
        public void AlternatorUserAgentApplyToRequestReplacesAwsSdkUserAgentHeaderTest()
        {
            var token = GetAlternatorUserAgentToken();
            var applyTo = GetAlternatorUserAgentApplyTo();
            var request = new PutItemRequest();
            var headers = new Dictionary<string, string>
            {
                ["User-Agent"] = "aws-sdk-dotnet/4.x",
            };

            applyTo(request, headers);

            Assert.That(headers["User-Agent"], Is.EqualTo(token));
            Assert.That(headers["User-Agent"], Does.Not.Contain("aws-sdk-dotnet"));
        }

        [Test]
        public void AlternatorUserAgentSupportsReplacementTransformAndRemovalTest()
        {
            var token = GetAlternatorUserAgentToken();
            var applyTo = GetAlternatorUserAgentApplyToWithOptions();
            var replaceRequest = new PutItemRequest();
            var replaceHeaders = new Dictionary<string, string>
            {
                ["User-Agent"] = "aws-sdk-dotnet/4.x",
            };

            applyTo(replaceRequest, replaceHeaders, _ => "custom/1", false);
            Assert.That(replaceHeaders["User-Agent"], Is.EqualTo("custom/1"));

            var transformRequest = new PutItemRequest();
            var transformHeaders = new Dictionary<string, string>
            {
                ["User-Agent"] = "aws-sdk-dotnet/4.x",
            };
            applyTo(transformRequest, transformHeaders, userAgent => "prefix " + userAgent + " suffix", true);
            Assert.That(transformHeaders["User-Agent"], Is.EqualTo("prefix " + token + " suffix"));

            var removeRequest = new PutItemRequest();
            var removeHeaders = new Dictionary<string, string>
            {
                ["User-Agent"] = "aws-sdk-dotnet/4.x",
            };
            applyTo(removeRequest, removeHeaders, _ => null, false);
            Assert.That(removeHeaders, Does.Not.ContainKey("User-Agent"));
        }

        [Test]
        public void AlternatorUserAgentTokenMatchesJavaStyleProductTest()
        {
            var token = GetAlternatorUserAgentToken();

            Assert.That(token, Does.StartWith("scylladb-alternator-client-csharp/"));
            Assert.That(token, Does.Not.Contain(" "));
            Assert.That(token, Does.Not.EndWith("/unknown"));
        }

        [Test]
        public void GzipRequestPipelineHandlerCompressesBytesTest()
        {
            var handler = new GzipRequestPipelineHandler(1024);
            var originalBytes = System.Text.Encoding.UTF8.GetBytes(new string('x', 2048));
            var compressedBytes = GzipRequestPipelineHandler.GzipCompress(originalBytes);

            using var compressedStream = new MemoryStream(compressedBytes);
            using var gzipStream = new System.IO.Compression.GZipStream(
                compressedStream,
                System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzipStream.CopyTo(output);

            Assert.That(handler, Is.Not.Null);
            Assert.That(output.ToArray(), Is.EqualTo(originalBytes));
            Assert.That(compressedBytes.Length, Is.LessThan(originalBytes.Length));
        }

        [Test]
        public void GzipRequestPipelineHandlerMarksRequestsAtOrAboveThresholdTest()
        {
            var handler = new GzipRequestPipelineHandler(10);
            var belowThreshold = CreateDefaultRequest(new byte[9]);
            var atThreshold = CreateDefaultRequest(new byte[10]);
            var aboveThreshold = CreateDefaultRequest(new byte[11]);

            InvokeCompressRequest(handler, belowThreshold);
            InvokeCompressRequest(handler, atThreshold);
            InvokeCompressRequest(handler, aboveThreshold);

            Assert.That(belowThreshold.CompressionAlgorithm, Is.Not.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(atThreshold.CompressionAlgorithm, Is.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(aboveThreshold.CompressionAlgorithm, Is.EqualTo(CompressionEncodingAlgorithm.gzip));
        }

        [Test]
        public void GzipRequestPipelineHandlerPreservesBodylessAndAlreadyCompressedRequestsTest()
        {
            var zeroThresholdHandler = new GzipRequestPipelineHandler(0);
            var emptyContent = CreateDefaultRequest(Array.Empty<byte>());
            var bodyless = CreateDefaultRequest();
            var alreadyCompressed = CreateDefaultRequest(new byte[10]);
            var alreadyCompressedCaseInsensitive = CreateDefaultRequest(new byte[10]);
            alreadyCompressed.Headers["Content-Encoding"] = "br, gzip";
            alreadyCompressedCaseInsensitive.Headers["Content-Encoding"] = "GZip";

            Assert.DoesNotThrow(new Action(() => InvokeCompressRequest(zeroThresholdHandler, null)));
            InvokeCompressRequest(zeroThresholdHandler, emptyContent);
            InvokeCompressRequest(zeroThresholdHandler, bodyless);
            InvokeCompressRequest(zeroThresholdHandler, alreadyCompressed);
            InvokeCompressRequest(zeroThresholdHandler, alreadyCompressedCaseInsensitive);

            Assert.That(emptyContent.CompressionAlgorithm, Is.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(bodyless.CompressionAlgorithm, Is.Not.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(alreadyCompressed.CompressionAlgorithm, Is.Not.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(alreadyCompressedCaseInsensitive.CompressionAlgorithm, Is.Not.EqualTo(CompressionEncodingAlgorithm.gzip));
        }

        [Test]
        public void GzipRequestPipelineHandlerUsesRemainingSeekableStreamLengthTest()
        {
            var handler = new GzipRequestPipelineHandler(10);
            using var belowThresholdStream = new MemoryStream(new byte[15]);
            using var atThresholdStream = new MemoryStream(new byte[15]);
            belowThresholdStream.Position = 6;
            atThresholdStream.Position = 5;
            var belowThreshold = CreateDefaultRequest(contentStream: belowThresholdStream);
            var atThreshold = CreateDefaultRequest(contentStream: atThresholdStream);

            InvokeCompressRequest(handler, belowThreshold);
            InvokeCompressRequest(handler, atThreshold);

            Assert.That(belowThreshold.CompressionAlgorithm, Is.Not.EqualTo(CompressionEncodingAlgorithm.gzip));
            Assert.That(atThreshold.CompressionAlgorithm, Is.EqualTo(CompressionEncodingAlgorithm.gzip));
        }

        [Test]
        public void GzipRequestPipelineHandlerCompressesUnseekableStreamsTest()
        {
            var handler = new GzipRequestPipelineHandler(1024);
            using var stream = new UnseekableMemoryStream(new byte[8]);
            var request = CreateDefaultRequest(contentStream: stream);

            InvokeCompressRequest(handler, request);

            Assert.That(request.CompressionAlgorithm, Is.EqualTo(CompressionEncodingAlgorithm.gzip));
        }

        private static (string DirectoryPath, string CertificatePath, string PrivateKeyPath) CreateTemporaryClientCertificateFiles()
        {
            var directory = Directory.CreateTempSubdirectory("alternator-client-cert-").FullName;
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(
                "CN=alternator-client-test",
                rsa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddMinutes(-1),
                DateTimeOffset.UtcNow.AddDays(1));
            var certificatePath = Path.Combine(directory, "client.crt");
            var privateKeyPath = Path.Combine(directory, "client.key");
            File.WriteAllText(certificatePath, certificate.ExportCertificatePem());
            File.WriteAllText(privateKeyPath, rsa.ExportPkcs8PrivateKeyPem());
            return (directory, certificatePath, privateKeyPath);
        }

        private static X509Certificate2 CreateSelfSignedCertificate(string subjectName, bool certificateAuthority)
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(
                subjectName,
                rsa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority, false, 0, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            using var certificate = request.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddMinutes(-1),
                DateTimeOffset.UtcNow.AddDays(1));
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        }

        private static X509Certificate2 CreateIssuedCertificate(string subjectName, X509Certificate2 issuer)
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(
                subjectName,
                rsa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            var serialNumber = RandomNumberGenerator.GetBytes(16);
            using var certificate = request.Create(
                issuer,
                DateTimeOffset.UtcNow.AddMinutes(-1),
                new DateTimeOffset(issuer.NotAfter).AddMinutes(-1),
                serialNumber);
            using var certificateWithPrivateKey = certificate.CopyWithPrivateKey(rsa);
            return X509CertificateLoader.LoadPkcs12(certificateWithPrivateKey.Export(X509ContentType.Pkcs12), null);
        }

        private static DefaultRequest CreateDefaultRequest(byte[] content = null!, Stream? contentStream = null)
        {
            return new DefaultRequest(new GetItemRequest(), "dynamodb")
            {
                Content = content,
                ContentStream = contentStream,
            };
        }

        private static HttpResponseMessage CreateCompressedResponse(byte[] content, string contentEncoding)
        {
            var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(content),
            };
            response.Content.Headers.ContentEncoding.Add(contentEncoding);
            response.Content.Headers.ContentLength = content.Length;
            return response;
        }

        private static byte[] Compress(string value, ResponseCompressionAlgorithm algorithm)
        {
            var data = System.Text.Encoding.UTF8.GetBytes(value);
            using var output = new MemoryStream();
            using (var compressed = CreateCompressionStream(output, algorithm))
            {
                compressed.Write(data, 0, data.Length);
            }

            return output.ToArray();
        }

        private static Stream CreateCompressionStream(Stream output, ResponseCompressionAlgorithm algorithm)
        {
            return algorithm switch
            {
                ResponseCompressionAlgorithm.Gzip => new GZipStream(output, CompressionLevel.Fastest, true),
                ResponseCompressionAlgorithm.Deflate => new DeflateStream(output, CompressionLevel.Fastest, true),
                _ => throw new ArgumentException("Unsupported response compression algorithm: " + algorithm, nameof(algorithm)),
            };
        }

        private static X509Certificate2 LoadSystemTrustedCertificate()
        {
            var certificate = TryLoadSystemTrustedCertificate(StoreLocation.CurrentUser)
                ?? TryLoadSystemTrustedCertificate(StoreLocation.LocalMachine);
            if (certificate == null)
            {
                Assert.Ignore("No system root certificate is available for TLS validation tests.");
            }

            return certificate;
        }

        private static X509Certificate2? TryLoadSystemTrustedCertificate(StoreLocation storeLocation)
        {
            using var store = new X509Store(StoreName.Root, storeLocation);
            store.Open(OpenFlags.ReadOnly);
            var now = DateTime.Now;
            var certificate = store.Certificates
                .FirstOrDefault(candidate => candidate.NotBefore <= now && candidate.NotAfter >= now);
            return certificate == null
                ? null
                : X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        }

        private static void InvokeCompressRequest(GzipRequestPipelineHandler handler, IRequest? request)
        {
            var method = typeof(GzipRequestPipelineHandler).GetMethod(
                "CompressRequest",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);

            try
            {
                method!.Invoke(handler, new object?[] { request });
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
        }

        private static bool InvokeValidateCertificate(
            TlsConfig tlsConfig,
            X509Certificate2 certificate,
            X509Chain chain,
            SslPolicyErrors sslPolicyErrors)
        {
            var factoryType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorHttpClientFactory");
            Assert.That(factoryType, Is.Not.Null);

            var method = factoryType!.GetMethod(
                "ValidateCertificate",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                null,
                new[] { typeof(TlsConfig), typeof(X509Certificate2), typeof(X509Chain), typeof(SslPolicyErrors) },
                null);
            Assert.That(method, Is.Not.Null);
            var value = method!.Invoke(null, new object?[] { tlsConfig, certificate, chain, sslPolicyErrors });
            Assert.That(value, Is.Not.Null);
            return (bool)value!;
        }

        private static HttpClientHandler CreateAlternatorHttpClientHandler(
            TlsConfig tlsConfig,
            int maxConnections,
            Action<HttpClientHandler> customizer)
        {
            var factoryType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorHttpClientFactory");
            Assert.That(factoryType, Is.Not.Null);

            var method = factoryType!.GetMethod(
                "CreateHandler",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            object? value;
            try
            {
                value = method!.Invoke(null, new object?[] { tlsConfig, maxConnections, customizer });
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }

            Assert.That(value, Is.Not.Null);
            return (HttpClientHandler)value!;
        }

        private static SocketsHttpHandler CreateAlternatorSocketsHttpHandler(
            AlternatorConfig config,
            Action<SocketsHttpHandler> customizer)
        {
            var factoryType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorHttpClientFactory");
            Assert.That(factoryType, Is.Not.Null);

            var method = factoryType!.GetMethod(
                "CreateSocketsHandler",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            var value = method!.Invoke(null, new object?[] { config, customizer });
            Assert.That(value, Is.Not.Null);
            return (SocketsHttpHandler)value!;
        }

        private static string GetAlternatorUserAgentToken()
        {
            var userAgentType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorUserAgent");
            Assert.That(userAgentType, Is.Not.Null);

            var property = userAgentType!.GetProperty(
                "UserAgentToken",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(property, Is.Not.Null);
            var value = property!.GetValue(null);
            Assert.That(value, Is.Not.Null);
            return (string)value!;
        }

        private static Action<AmazonWebServiceRequest, IDictionary<string, string>> GetAlternatorUserAgentApplyTo()
        {
            var userAgentType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorUserAgent");
            Assert.That(userAgentType, Is.Not.Null);

            var method = userAgentType!.GetMethod(
                "ApplyTo",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                null,
                new[] { typeof(AmazonWebServiceRequest), typeof(IDictionary<string, string>) },
                null);
            Assert.That(method, Is.Not.Null);
            return (request, headers) => method!.Invoke(null, new object[] { request, headers });
        }

        private static Action<AmazonWebServiceRequest, IDictionary<string, string>, Func<string, string?>?, bool> GetAlternatorUserAgentApplyToWithOptions()
        {
            var userAgentType = typeof(AlternatorConfig).Assembly.GetType("ScyllaDB.Alternator.AlternatorUserAgent");
            Assert.That(userAgentType, Is.Not.Null);

            var method = userAgentType!.GetMethod(
                "ApplyTo",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                null,
                new[] { typeof(AmazonWebServiceRequest), typeof(IDictionary<string, string>), typeof(Func<string, string>), typeof(bool) },
                null);
            Assert.That(method, Is.Not.Null);
            return (request, headers, transformer, appendDefaultToken) =>
                method!.Invoke(null, new object?[] { request, headers, transformer, appendDefaultToken });
        }

        private static void InvokeUpdateLiveNodes(AlternatorLiveNodes liveNodes)
        {
            var method = typeof(AlternatorLiveNodes).GetMethod(
                "UpdateLiveNodes",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method!.Invoke(liveNodes, Array.Empty<object>());
        }

        private sealed class TestHttpResponse
        {
            internal TestHttpResponse(HttpStatusCode statusCode, string body)
            {
                this.StatusCode = statusCode;
                this.Body = body;
            }

            internal HttpStatusCode StatusCode { get; }

            internal string Body { get; }
        }

        private sealed class CountingKeepAliveHttpServer : IDisposable
        {
            private readonly TcpListener listener;
            private readonly IReadOnlyList<TestHttpResponse> responses;
            private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
            private readonly Task worker;
            private int acceptCount;
            private int requestCount;
            private bool disposed;

            internal CountingKeepAliveHttpServer(IReadOnlyList<TestHttpResponse> responses)
            {
                this.responses = responses;
                this.listener = new TcpListener(IPAddress.Loopback, 0);
                this.listener.Start();
                var endpoint = (IPEndPoint)this.listener.LocalEndpoint;
                this.BaseUri = new Uri($"http://127.0.0.1:{endpoint.Port}/");
                this.worker = Task.Run(this.RunAsync);
            }

            internal Uri BaseUri { get; }

            internal int AcceptCount => Volatile.Read(ref this.acceptCount);

            internal int RequestCount => Volatile.Read(ref this.requestCount);

            internal string? LastRequestHeaders { get; private set; }

            public void Dispose()
            {
                if (this.disposed)
                {
                    return;
                }

                this.disposed = true;
                this.cancellation.Cancel();
                this.listener.Stop();
                try
                {
                    this.worker.Wait(TimeSpan.FromSeconds(5));
                }
                catch (AggregateException exception) when (exception.InnerExceptions.All(IsExpectedShutdownException))
                {
                }

                this.cancellation.Dispose();
            }

            internal async Task WaitAsync()
            {
                await this.worker.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }

            private static bool IsExpectedShutdownException(Exception exception)
            {
                return exception is OperationCanceledException || exception is ObjectDisposedException;
            }

            private static int FindHeaderEnd(List<byte> buffer)
            {
                for (var i = 3; i < buffer.Count; i++)
                {
                    if (buffer[i - 3] == '\r'
                        && buffer[i - 2] == '\n'
                        && buffer[i - 1] == '\r'
                        && buffer[i] == '\n')
                    {
                        return i + 1;
                    }
                }

                return -1;
            }

            private static async Task WriteResponseAsync(
                NetworkStream stream,
                TestHttpResponse response,
                bool keepAlive,
                CancellationToken cancellationToken)
            {
                var body = Encoding.UTF8.GetBytes(response.Body);
                var headers = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {(int)response.StatusCode} {response.StatusCode}\r\n" +
                    "Content-Type: application/json\r\n" +
                    $"Content-Length: {body.Length}\r\n" +
                    $"Connection: {(keepAlive ? "keep-alive" : "close")}\r\n" +
                    "\r\n");
                await stream.WriteAsync(headers, 0, headers.Length, cancellationToken).ConfigureAwait(false);
                await stream.WriteAsync(body, 0, body.Length, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            private async Task<bool> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
            {
                var buffer = new List<byte>();
                var chunk = new byte[256];
                var headerEnd = -1;
                while (headerEnd < 0)
                {
                    var read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return false;
                    }

                    buffer.AddRange(chunk.Take(read));
                    headerEnd = FindHeaderEnd(buffer);
                }

                var headerText = Encoding.ASCII.GetString(buffer.Take(headerEnd).ToArray());
                this.LastRequestHeaders = headerText;
                var contentLength = 0;
                foreach (var line in headerText.Split("\r\n", StringSplitOptions.None))
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(line["Content-Length:".Length..].Trim(), out var parsedLength))
                    {
                        contentLength = parsedLength;
                    }
                }

                var remaining = contentLength - (buffer.Count - headerEnd);
                while (remaining > 0)
                {
                    var read = await stream.ReadAsync(chunk, 0, Math.Min(chunk.Length, remaining), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return false;
                    }

                    remaining -= read;
                }

                return true;
            }

            private async Task RunAsync()
            {
                try
                {
                    while (!this.cancellation.IsCancellationRequested && this.RequestCount < this.responses.Count)
                    {
                        using var client = await this.listener.AcceptTcpClientAsync(this.cancellation.Token).ConfigureAwait(false);
                        Interlocked.Increment(ref this.acceptCount);
                        using var stream = client.GetStream();
                        while (!this.cancellation.IsCancellationRequested && this.RequestCount < this.responses.Count)
                        {
                            var hasRequest = await this.ReadRequestAsync(stream, this.cancellation.Token).ConfigureAwait(false);
                            if (!hasRequest)
                            {
                                break;
                            }

                            var index = Interlocked.Increment(ref this.requestCount) - 1;
                            await WriteResponseAsync(
                                stream,
                                this.responses[index],
                                index + 1 < this.responses.Count,
                                this.cancellation.Token).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception exception) when (this.cancellation.IsCancellationRequested && IsExpectedShutdownException(exception))
                {
                }
            }
        }

        private sealed class UnseekableMemoryStream : MemoryStream
        {
            internal UnseekableMemoryStream(byte[] buffer)
                : base(buffer)
            {
            }

            public override bool CanSeek => false;
        }

        private sealed class CapturingHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> responseFactory;

            internal CapturingHttpMessageHandler()
                : this(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK))
            {
            }

            internal CapturingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            {
                this.responseFactory = responseFactory;
            }

            internal HttpRequestMessage? Request { get; private set; }

            internal bool Disposed { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Request = request;
                return Task.FromResult(this.responseFactory(request));
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    this.Disposed = true;
                }

                base.Dispose(disposing);
            }
        }
    }
}
