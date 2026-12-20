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

using System.Text;
using System.Net.Sockets;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Hermod.SSH;
using org.GraphDefined.Vanaheimr.Hermod.SSH.Client;

using org.GraphDefined.Vanaheimr.Mimir.CLI.Systemd;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Tests
{

    /// <summary>
    /// The command line over SSH, as the program starts it: the first login
    /// with a key given by --authorize-ssh-key, 'who', its own log, 'quit' -
    /// and a session that ends when its login is taken out of @admins.
    /// </summary>
    [TestFixture]
    public class SSHTests
    {

        #region Data

        private String         directory  = null!;
        private ISshHostKey    adminKey   = null!;
        private MimirInstance  instance   = null!;

        #endregion

        #region SetUp() / TearDown()

        [SetUp]
        public async Task SetUp()
        {

            directory  = Path.Combine(Path.GetTempPath(), "mimircli-tests", Guid.NewGuid().ToString("N"));
            adminKey   = SshHostKey.GenerateEd25519();

            Directory.CreateDirectory(directory);

            var keyFile = Path.Combine(directory, "admin.pub");
            File.WriteAllText(keyFile, SshPublicKey.FromHostKey(adminKey, "admin@test").ToAuthorizedKeyLine());

            var settings = new ServerSettings {
                               ConfigDirectory  = Path.Combine(directory, "config"),
                               DataDirectory    = Path.Combine(directory, "data"),
                               WebListenAddress = "localhost",
                               WebPort          = 0,
                               SSHPort          = 0,
                               UseTLS           = false,
                               ConsoleLogLevel  = null,
                               Service          = SystemdService.None
                           };

            settings.AuthorizeSSHKeys.Add((Configuration.FirstAccountName, keyFile));

            instance = new MimirInstance(settings, new CLILogger(null));

            await instance.Start();

        }

        [TearDown]
        public async Task TearDown()
        {

            await instance.DisposeAsync();

            try { Directory.Delete(directory, true); } catch { }

        }

        #endregion


        [Test]
        public void TheFirstStart_MakesAHostKey_AndTheBannerShowsIt()
        {

            var banner = String.Join("\n", Banner.Lines(instance));

            Assert.Multiple(() => {
                Assert.That(File.Exists(instance.Settings.SSHHostKeyPath),  Is.True);
                Assert.That(instance.Generated,                             Has.Some.Contains("SSH host key"));
                Assert.That(instance.SSH!.Port,                             Is.Not.EqualTo(0));
                Assert.That(banner,                                         Does.Contain(instance.SSH.HostKey));
                Assert.That(banner,                                         Does.Contain($"ssh -p {instance.SSH.Port} "));
                Assert.That(banner,                                         Does.Contain($"with a key: {Configuration.FirstAccountName}"));
                Assert.That(Banner.Lines(instance).Where(line => line.Length > Usage.Width && !line.Contains(directory) && !line.Contains("SHA256:")), Is.Empty);
            });

        }

        [Test]
        public void TheSyncSubsystem_IsServed_WithTheReplication()
        {

            // Without the replicator, sync clients over SSH would get neither
            // a feed nor the servers to fail over to.
            Assert.That(instance.SSH!.SyncSubsystem,               Is.Not.Null);
            Assert.That(instance.SSH.SyncSubsystem!.Replication,   Is.SameAs(instance.Replication));

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task TheCommandLineIsServedOverSSH_WithItsOwnLog_UntilQuit(CancellationToken CancellationToken)
        {

            await using var client  = await Connect(Configuration.FirstAccountName, adminKey, CancellationToken);
            await using var shell   = await OpenShell(client, CancellationToken);

            var screen = new StringBuilder();
            _ = ReadInto(shell, screen, CancellationToken);

            await WaitFor(screen, $"signed in as '{Configuration.FirstAccountName}'", CancellationToken);
            await WaitFor(screen, $"{Configuration.FirstAccountName}@{instance.Settings.Hostname}> ", CancellationToken);

            await shell.WriteAsync("who\r", CancellationToken);
            await WaitFor(screen, "<- you", CancellationToken);

            await shell.WriteAsync("log debug\r", CancellationToken);
            await WaitFor(screen, "This session shows the log from debug up now", CancellationToken);

            Assert.That(instance.Logger.MinimumLevel, Is.Null, "the console's level is the console's");

            instance.Logger.Log(LogLevel.Debug, "a line for the session");
            await WaitFor(screen, "a line for the session", CancellationToken);

            await shell.WriteAsync("quit\r", CancellationToken);
            await shell.Closed.WaitAsync(CancellationToken);

            Assert.Multiple(() => {
                Assert.That(shell.ExitStatus.Result,  Is.EqualTo(0));
                Assert.That(instance.Server,          Is.Not.Null, "quit over SSH leaves the session, not the server");
                Assert.That(instance.SSH!.Sessions,   Is.Empty);
            });

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task ASessionWhoseLoginLeavesTheAdministrators_IsEndedAndSaysWhy(CancellationToken CancellationToken)
        {

            await using var client  = await Connect(Configuration.FirstAccountName, adminKey, CancellationToken);
            await using var shell   = await OpenShell(client, CancellationToken);

            var screen = new StringBuilder();
            _ = ReadInto(shell, screen, CancellationToken);

            await WaitFor(screen, "signed in as", CancellationToken);

            var console = new MimirCLI(instance);
            var said    = String.Join("\n", await new UserCommand(console).Execute([ "user", "groups", Configuration.FirstAccountName, "family" ], CancellationToken));

            Assert.That(said, Does.Contain("@family"));

            await WaitFor(screen, "This session was ended", CancellationToken);
            await shell.Closed.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

            Assert.That(instance.SSH!.Sessions, Is.Empty);

            await Assert.CatchAsync<Exception>(async () => {
                await using var again = await Connect(Configuration.FirstAccountName, adminKey, CancellationToken);
                await using var none  = await OpenShell(again, CancellationToken);
                await none.Closed.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);
                throw new InvalidOperationException("closed");
            }, "outside @admins there is no command line");

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task KeysAreGivenAndTaken_AtTheCommandLine(CancellationToken CancellationToken)
        {

            var console = new MimirCLI(instance);
            var user    = new UserCommand(console);
            var other   = SshHostKey.GenerateEd25519();
            var line    = SshPublicKey.FromHostKey(other, "laptop").ToAuthorizedKeyLine();

            async Task<String> Run(params String[] Words)
                => String.Join("\n", await user.Execute(Words, CancellationToken));

            Assert.That(await Run([ "user", "keys", "admin", "add", .. line.Split(' ') ]),  Does.Contain("may sign in over SSH"));
            Assert.That(await Run("user", "keys", "admin"),                                Does.Contain("laptop"));
            Assert.That(await Run("user", "keys", "admin", "add", "-----BEGIN", "OPENSSH", "PRIVATE", "KEY-----"), Does.Contain("private key"));

            await using (var client = await Connect("admin", other, CancellationToken))
                Assert.That(client, Is.Not.Null);

            // A shell with that key, and one with another: only the first is ended.
            await using (var client  = await Connect("admin", other,    CancellationToken))
            await using (var shell   = await OpenShell(client,          CancellationToken))
            await using (var stays   = await Connect("admin", adminKey, CancellationToken))
            await using (var staying = await OpenShell(stays,           CancellationToken))
            {

                var screen = new StringBuilder();
                _ = ReadInto(shell, screen, CancellationToken);

                var screen2 = new StringBuilder();
                _ = ReadInto(staying, screen2, CancellationToken);

                await WaitFor(screen,  "signed in as", CancellationToken);
                await WaitFor(screen2, "signed in as", CancellationToken);

                Assert.That(await Run("user", "keys", "admin", "remove", SshFingerprint.Sha256(other.PublicKeyBlob)),
                            Does.Contain("Took").And.Contain("; the session over SSH it signed in with is ended."));

                await WaitFor(screen, "This session was ended", CancellationToken);
                await shell.Closed.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

                Assert.That(instance.SSH!.Sessions.Select(session => session.Key), Is.EqualTo(new[] { SshFingerprint.Sha256(adminKey.PublicKeyBlob) }));

            }

            // Without a session.
            Assert.That(await Run([ "user", "keys", "admin", "add", .. line.Split(' ') ]),  Does.Contain("may sign in over SSH"));
            Assert.That(await Run("user", "keys", "admin", "remove", SshFingerprint.Sha256(other.PublicKeyBlob)),
                        Does.Contain("; no session over SSH was signed in with it."));

            Assert.That(await Run("user", "add", "bob", "bobs-password"), Does.Contain("'bob'"));
            Assert.That(await Run([ "user", "keys", "bob", "add", .. line.Split(' ') ]), Does.Contain("may sign in"));
            Assert.That(await Run("user", "keys", "bob"),                                 Does.Contain("not in @admins, so not to the command line"));
            Assert.That(await Run("user", "remove", "bob"),                               Does.Contain("its 1 SSH key(s)"));
            Assert.That(instance.SSHKeys.Of("bob"),                                       Is.Empty);

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task AOneTimePasswordSecret_IsMadeAtTheCommandLine_AndSignsIn(CancellationToken CancellationToken)
        {

            var console = new MimirCLI(instance);
            var user    = new UserCommand(console);

            async Task<String> Run(params String[] Words)
                => String.Join("\n", await user.Execute(Words, CancellationToken));

            Assert.That(await Run("user", "totp", "admin"),         Does.Contain("has no one-time password secret"));

            var made    = await Run("user", "totp", "admin", "new");
            var secret  = instance.Totp.Of("admin")!.SharedSecret;

            Assert.That(made,                                       Does.Contain($"  {secret}"));
            Assert.That(made,                                       Does.Contain("account admin --totp"));
            Assert.That(await Run("user", "totp", "admin"),         Does.Contain("has a one-time password secret").And.Not.Contain(secret), "shown once");

            // Over SSH, as keyboard-interactive.
            await using (var client = await SSHClient.Connect("127.0.0.1",
                                                              IPPort.Parse(instance.SSH!.Port),
                                                              new SSHClientOptions {
                                                                  Username             = User_Id.Parse("admin"),
                                                                  KeyboardInteractive  = HermodTotpKeyboardInteractive.Answer(instance.Totp.Of("admin")!),
                                                                  VerifyHostKey        = blob => instance.SSH.HostKey.EndsWith(SshFingerprint.Sha256(blob))
                                                              },
                                                              CancellationToken))
                Assert.That(client, Is.Not.Null);

            Assert.That(await Run("user", "totp", "admin", "remove"), Does.Contain("Took the one-time password secret"));
            Assert.That(await Run("user", "totp", "admin", "remove"), Does.Contain("has no one-time password secret"));

            Assert.That(await Run("user", "add", "bob", "bobs-password"), Does.Contain("'bob'"));
            await Run("user", "totp", "bob", "new");
            Assert.That(await Run("user", "remove", "bob"),               Does.Contain("its one-time password secret"));
            Assert.That(instance.Totp.Of("bob"),                          Is.Null);

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task EveryLoginWithAKey_GetsItsFilesOverSftp(CancellationToken CancellationToken)
        {

            var console  = new MimirCLI(instance);
            var bobKey   = SshHostKey.GenerateEd25519();

            Assert.That(String.Join("\n", await new UserCommand(console).Execute([ "user", "add", "bob", "bobs-password" ], CancellationToken)), Does.Contain("'bob'"));
            Assert.That(String.Join("\n", await new UserCommand(console).Execute([ "user", "keys", "bob", "add", .. SshPublicKey.FromHostKey(bobKey, "bob").ToAuthorizedKeyLine().Split(' ') ], CancellationToken)),
                        Does.Contain("to its files over SFTP; the command line is for @admins"));

            Assert.That(String.Join("\n", Banner.Lines(instance)), Does.Contain($"sftp -P {instance.SSH!.Port} ").And.Contain("with a key: admin, bob"));

            await using var client  = await Connect("bob", bobKey, CancellationToken);
            await using var sftp    = await client.OpenSFTPClient(CancellationToken);

            await sftp.UploadAsync("notes.txt", "notes"u8.ToArray(), CancellationToken);

            Assert.Multiple(async () => {
                Assert.That(File.ReadAllText(Path.Combine(instance.Settings.DataDirectory, "homes", "bob", "notes.txt")), Is.EqualTo("notes"));
                Assert.That(String.Join("\n", await new WhoCommand(console).Execute([ "who" ], CancellationToken)),           Does.Contain("bob").And.Contain("SFTP"));
                Assert.That(String.Join("\n", await new SessionsCommand(console).Execute([ "sessions" ], CancellationToken)), Does.Contain("the files over SFTP"));
            });

        }

        [Test]
        public async Task Who_SaysWhereThereIsNoSSH()
        {

            var console = new MimirCLI(instance);

            Assert.That((await new WhoCommand(console).Execute([ "who" ], CancellationToken.None)).Single(), Does.StartWith("Nobody is signed in over SSH"));

            var settings = new ServerSettings {
                               ConfigDirectory  = Path.Combine(directory, "config2"),
                               DataDirectory    = Path.Combine(directory, "data2"),
                               WebListenAddress = "localhost",
                               WebPort          = 0,
                               SSHEnabled       = false,
                               UseTLS           = false,
                               ConsoleLogLevel  = null,
                               Service          = SystemdService.None
                           };

            await using var withoutSSH = new MimirInstance(settings, new CLILogger(null));
            await withoutSSH.Start();

            Assert.That((await new WhoCommand(new MimirCLI(withoutSSH)).Execute([ "who" ], CancellationToken.None)).Single(), Does.Contain("--no-ssh"));
            Assert.That(String.Join("\n", Banner.Lines(withoutSSH)), Does.Contain("off (--no-ssh)"));

        }


        #region (private) Connect(Login, Key, CancellationToken) / OpenShell(Client, CancellationToken)

        /// <summary>
        /// Sign in over SSH, trusting only the host key the banner names.
        /// </summary>
        private ValueTask<SSHClient> Connect(String Login, ISshHostKey Key, CancellationToken CancellationToken)

            => SSHClient.Connect("127.0.0.1",
                                 IPPort.Parse(instance.SSH!.Port),
                                 new SSHClientOptions {
                                     Username       = User_Id.Parse(Login),
                                     Credentials    = [ Key ],
                                     VerifyHostKey  = blob => instance.SSH.HostKey.EndsWith(SshFingerprint.Sha256(blob))
                                 },
                                 CancellationToken);

        private static ValueTask<SshClientShell> OpenShell(SSHClient Client, CancellationToken CancellationToken)

            => Client.OpenShell(new SshPty("xterm", new SshWindowSize(120, 30), new Dictionary<Byte, UInt32>()),
                                CancellationToken: CancellationToken);

        #endregion

        #region (private static) ReadInto(Shell, Screen, CancellationToken) / WaitFor(Screen, Text, CancellationToken)

        private static async Task ReadInto(SshClientShell Shell, StringBuilder Screen, CancellationToken CancellationToken)
        {

            var buffer = new Byte[4096];

            try
            {
                while (await Shell.Output.ReadAsync(buffer, CancellationToken) is var read and > 0)
                    lock (Screen)
                        Screen.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }
            catch
            {
                // The session ended.
            }

        }

        private static async Task WaitFor(StringBuilder Screen, String Text, CancellationToken CancellationToken)
        {
            while (true)
            {

                lock (Screen)
                    if (Screen.ToString().Contains(Text))
                        return;

                await Task.Delay(20, CancellationToken);

            }
        }

        #endregion

    }


    /// <summary>
    /// Under systemd: the variables it sets, READY=1 and STOPPING=1, the
    /// first start's password in a file rather than in the journal.
    /// </summary>
    [TestFixture]
    public class SystemdTests
    {

        private String directory = null!;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "mimircli-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(directory, true); } catch { }
        }

        private MimirInstance FirstStartUnder(SystemdService Service)

            => new (new ServerSettings {
                        ConfigDirectory  = Path.Combine(directory, "config"),
                        DataDirectory    = Path.Combine(directory, "data"),
                        WebListenAddress = "localhost",
                        WebPort          = 0,
                        SSHPort          = 0,
                        UseTLS           = false,
                        ConsoleLogLevel  = null,
                        Service          = Service
                    },
                    new CLILogger(null));


        [TestCase(true,  "abc123", "/var/lib/mimir",                 true,  "/var/lib/mimir")]
        [TestCase(true,  "abc123", "/var/lib/mimir:/var/lib/other",  true,  "/var/lib/mimir")]
        [TestCase(true,  "abc123", null,                             true,  null)]
        [TestCase(true,  null,     "/var/lib/mimir",                 false, null)]
        [TestCase(false, "abc123", "/var/lib/mimir",                 false, null)]
        public void AServiceIsWhatSystemdStarted(Boolean OnLinux, String? InvocationId, String? StateDirectory, Boolean IsService, String? Expected)
        {

            var service = SystemdService.Of(name => name switch {
                                                        "INVOCATION_ID"    => InvocationId,
                                                        "STATE_DIRECTORY"  => StateDirectory,
                                                        _                  => null
                                                    },
                                            OnLinux);

            Assert.Multiple(() => {
                Assert.That(service.IsService,       Is.EqualTo(IsService));
                Assert.That(service.StateDirectory,  Is.EqualTo(Expected));
            });

        }

        [Test]
        public void WithoutASocketNothingIsTold()
        {
            Assert.Multiple(() => {
                Assert.That(SystemdService.None.Notify("READY=1"),                                       Is.False);
                Assert.That(new SystemdService(true, null, null).Notify("READY=1"),                      Is.False);
                Assert.That(new SystemdService(true, null, "/no/such/notify/socket").Notify("READY=1"),  Is.False, "a socket that is gone is no error");
            });
        }

        [Test]
        public async Task TheFirstPassword_GoesIntoAFile_NotIntoTheJournal()
        {

            var state = Directory.CreateDirectory(Path.Combine(directory, "state")).FullName;

            await using var instance = FirstStartUnder(new SystemdService(true, state));

            var banner = String.Join("\n", Banner.Lines(instance));
            var file   = Path.Combine(state, FirstStartFile.Name);

            Assert.Multiple(() => {
                Assert.That(instance.FirstStartFile,      Is.EqualTo(file));
                Assert.That(File.ReadAllText(file),       Does.Contain(instance.FirstAccountPassword!));
                Assert.That(banner,                       Does.Not.Contain(instance.FirstAccountPassword!));
                Assert.That(banner,                       Does.Contain("sudo cat").And.Contain(file));
            });

            if (!OperatingSystem.IsWindows())
                Assert.That(File.GetUnixFileMode(file), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));

        }

        /// <summary>
        /// With Type=notify, systemd takes the service for started once it says
        /// READY=1 - after its ports are bound - and for stopping once it says
        /// STOPPING=1, rather than for crashed.
        /// </summary>
        [Test]
        [CancelAfter(60_000)]
        public async Task TheServerSaysItIsReady_OnceItsPortsAreBound_AndThatItStops(CancellationToken CancellationToken)
        {

            // Windows has AF_UNIX for streams alone; systemd is Linux's.
            Assume.That(OperatingSystem.IsWindows(), Is.False);

            var path = Path.Combine(directory, "notify");

            using var systemd = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            systemd.Bind(new UnixDomainSocketEndPoint(path));

            var buffer = new Byte[4096];

            async Task<String> Heard()
                => Encoding.UTF8.GetString(buffer, 0, await systemd.ReceiveAsync(buffer, SocketFlags.None, CancellationToken));

            var instance = FirstStartUnder(new SystemdService(true, Directory.CreateDirectory(Path.Combine(directory, "state")).FullName, path));

            await instance.Start();

            var ready = await Heard();

            // Ready means: both ports answer.
            using (var http = new TcpClient())
                await http.ConnectAsync(System.Net.IPAddress.Loopback, instance.Server!.Port, CancellationToken);

            using (var ssh = new TcpClient())
                await ssh.ConnectAsync(System.Net.IPAddress.Loopback, instance.SSH!.Port, CancellationToken);

            await instance.DisposeAsync();

            var stopping = await Heard();

            Assert.Multiple(() => {
                Assert.That(ready.Split('\n'),  Does.Contain("READY=1"));
                Assert.That(ready,              Does.Contain("STATUS=Serving http://"));
                Assert.That(stopping,           Is.EqualTo("STOPPING=1\n"));
            });

        }

    }

}
