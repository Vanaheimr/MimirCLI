/*
 * Copyright (c) 2010-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of Vanaheimr MimirCLI <https://www.github.com/Vanaheimr/MimirCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.Hermod.Tests.ACME;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Tests
{

    /// <summary>
    /// --acme: the certificate of the hostname from an ACME certificate
    /// authority - Hermod's small one of the tests - proven by tls-alpn-01 on
    /// the server's own port, kept in config/acme, and the self-signed one
    /// shown until it is there.
    /// </summary>
    [TestFixture]
    public class AcmeTests
    {

        private const String Hostname = "files.example.org";

        private String           directory  = null!;
        private TestACMEServer?  ca;

        [SetUp]
        public async Task Start()
        {
            directory = Path.Combine(Path.GetTempPath(), "mimircli-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            ca        = await TestACMEServer.StartAsync();
        }

        [TearDown]
        public async Task Stop()
        {

            if (ca is not null)
                await ca.DisposeAsync();

            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);

        }

        private ServerSettings Settings(Uri AcmeDirectory)

            => new () {
                   Hostname           = Hostname,
                   ConfigDirectory    = Path.Combine(directory, "config"),
                   DataDirectory      = Path.Combine(directory, "data"),
                   WebListenAddress   = "localhost",
                   WebPort            = 0,
                   SSHEnabled         = false,
                   ConsoleLogLevel    = null,
                   Service            = Systemd.SystemdService.None,
                   AcmeContact        = "admin@example.org",
                   AcmeDirectoryURL   = AcmeDirectory,
                   AcmePollInterval   = TimeSpan.FromMilliseconds(100),
                   AcmeRetryInterval  = TimeSpan.FromMinutes(5)
               };

        private static MimirInstance New(ServerSettings Settings)
            => new (Settings, new CLILogger(null));

        /// <summary>
        /// The certificate a TLS client is shown for the hostname.
        /// </summary>
        private static async Task<X509Certificate2> ShownAsync(MimirInstance Instance)
        {

            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, Instance.Server!.Port);

            await using var tls = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                                                    TargetHost            = Hostname,
                                                    ApplicationProtocols  = [ SslApplicationProtocol.Http11 ]
                                                });

            return new X509Certificate2(tls.RemoteCertificate!);

        }

        private static async Task Until(Func<Boolean> Condition, String What)
        {

            var until = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);

            while (!Condition())
            {
                if (DateTimeOffset.UtcNow > until)
                    Assert.Fail($"Not within 30 s: {What}.");
                await Task.Delay(50);
            }

        }


        [Test]
        [CancelAfter(60_000)]
        public async Task TheCertificate_ComesFromTheAuthority_ProvenOnTheServersOwnPort(CancellationToken CancellationToken)
        {

            var settings = Settings(ca!.DirectoryURL);

            MimirInstance? instance = null;

            // The certificate authority's handshake goes to the server's port.
            ca.TLSALPN01EndPoint = () => new IPEndPoint(IPAddress.Loopback, instance!.Server!.Port);

            await using (instance = New(settings))
            {

                Assert.That(instance.Acme,                   Is.Not.Null);
                Assert.That(instance.CertificateSelfSigned,  Is.True, "until it is there, the self-signed one");
                Assert.That(String.Join("\n", Banner.Lines(instance)), Does.Contain("being fetched"));

                await instance.Start();

                await Until(() => instance.Acme!.Current is not null, "a certificate from the authority");

                var shown = await ShownAsync(instance);

                Assert.Multiple(() => {
                    Assert.That(shown.Issuer,                                          Is.EqualTo(ca.Intermediate.Subject), "the authority's");
                    Assert.That(shown.GetNameInfo(X509NameType.DnsName, false),       Is.EqualTo(Hostname));
                    Assert.That(ca.TLSALPN01ServerNames,                              Does.Contain(Hostname), "proven by tls-alpn-01");
                    Assert.That(instance.Acme!.Responder.Answered,                    Is.EqualTo(1), "on the server's own port");
                    Assert.That(instance.CertificateSelfSigned,                       Is.False);
                    Assert.That(instance.Certificate!.Thumbprint,                     Is.EqualTo(shown.Thumbprint));
                    Assert.That(File.Exists(Path.Combine(settings.AcmeDirectory, "account.pem")),    Is.True);
                    Assert.That(File.Exists(Path.Combine(settings.AcmeDirectory, "fullchain.pem")),  Is.True);
                    Assert.That(File.Exists(Path.Combine(settings.AcmeDirectory, "privkey.pem")),    Is.True);
                });

                var status = String.Join("\n", await new StatusCommand(new MimirCLI(instance)).Execute([ "status" ], CancellationToken));

                Assert.That(status, Does.Contain($"TLS certificate from {ca.DirectoryURL.Authority}, valid until"));

                // Everybody else is served as before - by the hostname, which
                // is what the certificate is for.
                var port = instance.Server!.Port;

                using var client = new HttpClient(new SocketsHttpHandler {
                                                      ConnectCallback = async (context, token) => {
                                                                            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                                                                            await socket.ConnectAsync(IPAddress.Loopback, port, token);
                                                                            return new NetworkStream(socket, ownsSocket: true);
                                                                        },
                                                      SslOptions = new SslClientAuthenticationOptions {
                                                                       RemoteCertificateValidationCallback = (_, _, _, _) => true
                                                                   }
                                                  }) {
                                       BaseAddress = new Uri($"https://{Hostname}:{port}/")
                                   };

                using (var answer = await client.GetAsync("api/v1/status", CancellationToken))
                    Assert.That(answer.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            }

            // The next start finds it, and asks the authority for nothing.
            var orders = ca.Orders;

            await using (instance = New(settings))
            {

                Assert.That(instance.Acme!.Current,         Is.Not.Null, "kept in config/acme");
                Assert.That(instance.CertificateSelfSigned,  Is.False);
                Assert.That(String.Join("\n", Banner.Lines(instance)), Does.Contain($", from {ca.DirectoryURL.Authority}").And.Not.Contain("being fetched"));

                await instance.Start();
                await Task.Delay(500, CancellationToken);

                Assert.That(ca.Orders,                                   Is.EqualTo(orders));
                Assert.That((await ShownAsync(instance)).Issuer,         Is.EqualTo(ca.Intermediate.Subject));

            }

        }

        [Test]
        [CancelAfter(60_000)]
        public async Task AnAuthorityThatCannotBeReached_StopsNothing(CancellationToken CancellationToken)
        {

            // A port nobody listens on.
            using var closed = new TcpListener(IPAddress.Loopback, 0);
            closed.Start();
            var port = ((IPEndPoint) closed.LocalEndpoint).Port;
            closed.Stop();

            var settings = Settings(new Uri($"http://127.0.0.1:{port}/directory"));

            await using var instance = New(settings);

            await instance.Start();

            await Until(() => instance.Acme!.LastError is not null, "the failure said");

            var shown = await ShownAsync(instance);

            Assert.Multiple(async () => {
                Assert.That(shown.Thumbprint,              Is.EqualTo(instance.FileCertificate!.Thumbprint), "the self-signed one, meanwhile");
                Assert.That(instance.CertificateSelfSigned, Is.True);
                Assert.That(instance.Acme!.LastError,      Does.Contain("could not be opened"));
                Assert.That(String.Join("\n", await new StatusCommand(new MimirCLI(instance)).Execute([ "status" ], CancellationToken)),
                            Does.Contain($"No TLS certificate from 127.0.0.1:{port} yet, the self-signed one is shown"));
            });

        }

        [Test]
        public void TheSwitches_AreTaken_AndWhatContradictsThemRefused()
        {

            var originalError = Console.Error;
            using var error   = new StringWriter();
            Console.SetError(error);

            try
            {

                var settings = new ServerSettings();

                Assert.That(Program.Parse([ "--hostname", Hostname, "--web-listen", "any", "--acme", "admin@example.org", "--acme-staging" ], settings), Is.Null);
                Assert.That(settings.UseAcme,           Is.True);
                Assert.That(settings.AcmeContact,       Is.EqualTo("admin@example.org"));
                Assert.That(settings.AcmeDirectoryURL,  Is.EqualTo(Hermod.ACME.ACMEClient.LetsEncryptStaging));

                var other = new ServerSettings();

                Assert.That(Program.Parse([ "--hostname", Hostname, "--web-listen", "any", "--acme", "admin@example.org", "--acme-directory", "https://ca.example.org/acme/directory" ], other), Is.Null);
                Assert.That(other.AcmeDirectoryURL, Is.EqualTo(new Uri("https://ca.example.org/acme/directory")));

                Assert.That(new ServerSettings().AcmeDirectoryURL, Is.EqualTo(Hermod.ACME.ACMEClient.LetsEncrypt), "Let's Encrypt by default");

                foreach (var (arguments, said) in new (String[], String)[] {
                             ([ "--hostname", Hostname, "--acme-staging" ],                                       "--acme <e-mail> as well"),
                             ([ "--hostname", Hostname, "--acme", "nobody" ],                                     "is no e-mail address"),
                             ([ "--hostname", Hostname, "--acme", "a@b.org?cc=c@d.org" ],                         "is no e-mail address"),
                             ([ "--hostname", Hostname, "--acme", "admin@example.org", "--no-tls" ],              "--no-tls and --acme contradict"),
                             ([ "--hostname", Hostname, "--acme", "admin@example.org", "--acme-directory", "ftp://x" ], "is no URL of an ACME directory"),
                             ([ "--acme", "admin@example.org" ],                                                  "needs the public hostname"),
                             ([ "--hostname", "192.0.2.7", "--acme", "admin@example.org" ],                       "needs the public hostname"),
                             ([ "--hostname", Hostname, "--acme", "admin@example.org" ],                          "it listens on localhost only. '--web-listen any' lets other machines in"),
                             ([ "--hostname", Hostname, "--acme", "admin@example.org", "--web-listen", "127.0.0.1" ], "it listens on 127.0.0.1 only"),
                             ([ "--hostname", Hostname, "--acme", "admin@example.org", "--web-listen", "[::1]" ],  "it listens on [::1] only")
                         })
                {
                    error.GetStringBuilder().Clear();
                    Assert.That(Program.Parse(arguments, new ServerSettings()), Is.EqualTo(2), String.Join(" ", arguments));
                    Assert.That(System.Text.RegularExpressions.Regex.Replace(error.ToString(), @"\s+", " "), Does.Contain(said), String.Join(" ", arguments));
                }

                var pfx = Path.Combine(directory, "given.pfx");
                File.WriteAllText(pfx, "");

                error.GetStringBuilder().Clear();
                Assert.That(Program.Parse([ "--hostname", Hostname, "--acme", "admin@example.org", "--certificate", pfx ], new ServerSettings()), Is.EqualTo(2));
                Assert.That(error.ToString(), Does.Contain("--certificate and --acme contradict"));

            }
            finally
            {
                Console.SetError(originalError);
            }

        }

    }

}
