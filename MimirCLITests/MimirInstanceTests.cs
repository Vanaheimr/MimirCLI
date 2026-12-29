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

using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Tests
{

    /// <summary>
    /// A server as the program starts it: what the first start makes, what a
    /// second start finds, HTTPS with the certificate it made, the banner and
    /// the commands of the prompt.
    /// </summary>
    [TestFixture]
    public class MimirInstanceTests
    {

        private String directory = null!;

        [SetUp]
        public void CreateDirectory()
        {
            directory = Path.Combine(Path.GetTempPath(), "mimircli-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [TearDown]
        public void RemoveDirectory()
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }

        private ServerSettings Settings(Boolean UseTLS = true)

            => new () {
                   ConfigDirectory  = Path.Combine(directory, "config"),
                   DataDirectory    = Path.Combine(directory, "data"),
                   WebListenAddress = "localhost",
                   WebPort          = 0,
                   SSHPort          = 0,
                   UseTLS           = UseTLS,
                   ConsoleLogLevel  = null,
                   // At a terminal, whatever started the test run.
                   Service          = Systemd.SystemdService.None
               };

        private static MimirInstance New(ServerSettings Settings)
            => new (Settings, new CLILogger(null));


        [Test]
        public async Task FirstStart_MakesWhatItNeeds_AndSaysSoOnce()
        {

            var settings = Settings();

            String password;

            await using (var first = New(settings))
            {

                Assert.That(first.FirstAccountPassword, Is.Not.Null);
                password = first.FirstAccountPassword!;

                Assert.That(first.Accounts.Authenticate(Configuration.FirstAccountName, password)?.IsIn(Configuration.AdminGroup), Is.True);
                Assert.That(first.Mounts.Find(VirtualPath.Parse(Configuration.SharedMountPath)), Is.Not.Null);
                Assert.That(first.CertificateSelfSigned, Is.True);
                Assert.That(first.Generated, Has.Count.EqualTo(3));

                Assert.That(File.Exists(settings.UsersFilePath),             Is.True);
                Assert.That(File.Exists(settings.MountsFilePath),            Is.True);
                Assert.That(File.Exists(settings.GeneratedCertificatePath),  Is.True);
                Assert.That(Directory.Exists(Path.Combine(settings.DataDirectory, Configuration.SharedMountDirectory)), Is.True);

                var banner = String.Join("\n", Banner.Lines(first));

                Assert.That(banner, Does.Contain(password));
                Assert.That(System.Text.RegularExpressions.Regex.Replace(banner, @"[\s│]+", " "),
                            Does.Contain($"The password is for the web. SSH takes a key, never a password: user keys {Configuration.FirstAccountName} add <public key>"));
                Assert.That(Banner.Lines(first, AtStart: false), Has.None.Contains(password));

            }

            await using (var second = New(settings))
            {

                Assert.That(second.FirstAccountPassword,  Is.Null);
                Assert.That(second.Generated,             Is.Empty);
                Assert.That(second.Accounts.Authenticate(Configuration.FirstAccountName, password), Is.Not.Null);

            }

        }

        [Test]
        public async Task ARemovedSharedMount_StaysRemoved()
        {

            var settings = Settings(UseTLS: false);

            await using (var first = New(settings))
                first.Mounts.Remove(VirtualPath.Parse(Configuration.SharedMountPath));

            await using var second = New(settings);

            Assert.That(second.Mounts.All, Is.Empty);

        }

        [Test]
        public async Task Server_AnswersOverHTTPS()
        {

            await using var instance = New(Settings());
            await instance.Start();

            Assert.That(instance.Server!.UsesTLS, Is.True);

            using var handler = new HttpClientHandler {
                                    // The certificate the first start made for localhost: trusted by nobody, but it has to be this one.
                                    ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate?.Thumbprint == instance.Certificate!.Thumbprint
                                };

            using var client  = new HttpClient(handler) { BaseAddress = new Uri($"https://localhost:{instance.Server.Port}/") };

            using var status  = await client.GetAsync("api/v1/status");

            Assert.That(status.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            using var json    = JsonDocument.Parse(await status.Content.ReadAsStringAsync());

            Assert.That(json.RootElement.GetProperty("service").GetString(), Is.EqualTo(Configuration.ServerName));

            using var index   = await client.GetAsync("/");

            Assert.That(index.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(index.Headers.Contains("Strict-Transport-Security"), Is.True);

        }

        [Test]
        public async Task Banner_KeepsTo80Columns_WhereItCan()
        {

            await using var instance = New(Settings());
            await instance.Start();

            var lines = Banner.Lines(instance);

            // Paths and fingerprints are as long as they are; everything else is wrapped.
            Assert.That(lines.Where(line => line.Length > Usage.Width && !line.Contains(directory) && !line.Contains("SHA256:") && !line.Contains("SHA-256 ")), Is.Empty);
            Assert.That(lines.Any(line => line.Contains("Read this")), Is.True);

            // The self-signed certificate's SHA-256, for sync clients and peers to pin.
            Assert.That(lines.Any(line => line.Contains($"SHA-256 {instance.CertificateFingerprint}")), Is.True);

        }

        [TestCase("localhost")]
        [TestCase("127.0.0.1")]
        public async Task Banner_SaysTheWebPortIsForThisMachineOnly_AndHowToOpenIt(String Listen)
        {

            var settings = Settings();
            settings.WebListenAddress = Listen;

            await using var instance = New(settings);
            await instance.Start();

            var banner = String.Join("\n", Banner.Lines(instance));

            Assert.That(banner, Does.Contain($"listening on {Listen} only,\n"));
            Assert.That(banner, Does.Contain($"port {instance.Server!.Port} - '--web-listen any' lets other machines in"));

        }

        [Test]
        public async Task Sessions_AreListed_AndEnded()
        {

            await using var instance = New(Settings(UseTLS: false));
            await instance.Start();

            instance.Accounts.Add("alice", "alices-password");

            var cli       = new MimirCLI(instance);
            var sessions  = new SessionsCommand(cli);

            Assert.That(String.Join("\n", await sessions.Execute([ "sessions" ], CancellationToken.None)), Does.Contain("No browser"));

            using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
            using var client  = new HttpClient(handler) { BaseAddress = new Uri($"http://localhost:{instance.Server!.Port}/") };

            using (var signIn = await client.PostAsync("api/v1/session", new StringContent("{\"login\":\"alice\",\"password\":\"alices-password\"}", System.Text.Encoding.UTF8, "application/json")))
                Assert.That(signIn.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            Assert.That(String.Join("\n", await sessions.Execute([ "sessions", "list" ], CancellationToken.None)), Does.Contain("alice"));
            Assert.That(String.Join("\n", await sessions.Execute([ "sessions", "end", "alice" ], CancellationToken.None)), Does.Contain("signed out of 1"));

            using (var after = await client.GetAsync("api/v1/session"))
                Assert.That(after.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task APasswordOfFewerThanTwelveCharacters_IsRefused(CancellationToken CancellationToken)
        {

            await using var instance = New(Settings(UseTLS: false));

            var never  = new TaskCompletionSource().Task;
            var output = new StringWriter();

            await new MimirCLI(instance).RunCommandsFrom(new StringReader("user add alice too-short\n" +
                                                                          "user add bob bobs-password\n" +
                                                                          "user passwd bob short\n"),
                                                         output,
                                                         never).WaitAsync(CancellationToken);

            Assert.Multiple(() => {
                Assert.That(instance.Accounts.Find("alice"),                         Is.Null, "not added");
                Assert.That(instance.Accounts.Authenticate("bob", "bobs-password"), Is.Not.Null, "the password kept");
                Assert.That(output.ToString(),                                       Does.Contain("A password has 12 characters at least; this one has 9.").And.
                                                                                     Contain("A password has 12 characters at least; this one has 5.").And.
                                                                                     Not.Contain("(Parameter"));
            });

        }

        [Test]
        [CancelAfter(30_000)]
        public async Task CommandsFromAPipe_AreRun_UntilQuit(CancellationToken CancellationToken)
        {

            await using var instance = New(Settings(UseTLS: false));

            var never  = new TaskCompletionSource().Task;
            var output = new StringWriter();

            var quit   = await new MimirCLI(instance).RunCommandsFrom(new StringReader("# the logins\n" +
                                                                                       "\n" +
                                                                                       "  user add alice \"alices password\"  \n" +
                                                                                       "nonsense\n" +
                                                                                       "quit\n" +
                                                                                       "user add bob bobs-password\n"),
                                                                      output,
                                                                      never).WaitAsync(CancellationToken);

            Assert.Multiple(() => {
                Assert.That(quit,                                                       Is.True, "'quit' says so");
                Assert.That(instance.Accounts.Authenticate("alice", "alices password"), Is.Not.Null, "quoted, as typed");
                Assert.That(instance.Accounts.Find("bob"),                              Is.Null, "nothing after 'quit'");
                Assert.That(output.ToString(),                                          Does.Contain("'alice'").And.Contain("Unknown command: nonsense"));
            });

            // The end of the input is not 'quit': the server keeps running.
            Assert.That(await new MimirCLI(instance).RunCommandsFrom(new StringReader("user add bob bobs-password\n"), output, never).WaitAsync(CancellationToken),
                        Is.False);
            Assert.That(instance.Accounts.Find("bob"), Is.Not.Null);

            // Stopped while it waits for a line that never comes.
            var stopped = new TaskCompletionSource();
            var pipe    = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.Out);
            using var reader = new StreamReader(new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.In, pipe.ClientSafePipeHandle));
            var waiting = new MimirCLI(instance).RunCommandsFrom(reader, output, stopped.Task);

            stopped.SetResult();

            Assert.That(await waiting.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken), Is.False);
            pipe.Dispose();

        }

        /// <summary>
        /// Reads as the console does: ReadLineAsync blocks until there is a line.
        /// </summary>
        private sealed class BlockingReader(ManualResetEventSlim Line) : TextReader
        {
            public override ValueTask<String?> ReadLineAsync(CancellationToken CancellationToken)
            {
                Line.Wait(CancellationToken.None);
                return ValueTask.FromResult<String?>(null);
            }
        }

        [Test]
        [CancelAfter(30_000)]
        public async Task AnInputThatBlocks_KeepsNobodyFromStopping(CancellationToken CancellationToken)
        {

            await using var instance = New(Settings(UseTLS: false));

            using var line = new ManualResetEventSlim();
            var stopped    = new TaskCompletionSource();

            try
            {

                // On a thread of its own, so that a call that blocks fails the test rather than hangs it.
                var running = Task.Run(() => new MimirCLI(instance).RunCommandsFrom(new BlockingReader(line), new StringWriter(), stopped.Task), CancellationToken);

                await Task.Delay(100, CancellationToken);
                stopped.SetResult();

                Assert.That(await running.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken), Is.False);

            }
            finally
            {
                line.Set();
            }

        }

        [DllImport("libc", EntryPoint = "kill")]
        private static extern Int32 Kill(Int32 ProcessId, Int32 Signal);

        /// <summary>
        /// The program itself: asked to stop the moment it says how, with an
        /// input that is open and says nothing, as a supervisor may hold it.
        /// </summary>
        [Test]
        [CancelAfter(60_000)]
        public async Task SIGTERM_AtTheReadyLine_WithAnOpenInput_StopsItCleanly(CancellationToken CancellationToken)
        {

            // Windows has no SIGTERM.
            Assume.That(OperatingSystem.IsWindows(), Is.False);

            var start = new ProcessStartInfo("dotnet") {
                            RedirectStandardInput   = true,
                            RedirectStandardOutput  = true
                        };

            foreach (var argument in new[] { typeof(MimirCLI).Assembly.Location,
                                             "--web-port", "0", "--no-ssh",
                                             "--config",   Path.Combine(directory, "config"),
                                             "--data",     Path.Combine(directory, "data") })
                start.ArgumentList.Add(argument);

            using var program = Process.Start(start)!;

            try
            {

                String? line;

                do
                    line = await program.StandardOutput.ReadLineAsync(CancellationToken);
                while (line is not null && !line.StartsWith("Press Ctrl+C to stop.", StringComparison.Ordinal));

                Assert.That(line,                  Is.Not.Null, "it never said that it runs");
                Assert.That(Kill(program.Id, 15),  Is.Zero);

                var rest = await program.StandardOutput.ReadToEndAsync(CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), CancellationToken);
                await program.WaitForExitAsync(CancellationToken);

                Assert.Multiple(() => {
                    Assert.That(program.ExitCode,  Is.Zero);
                    Assert.That(rest,              Does.Contain("Shutdown requested"));
                });

            }
            finally
            {
                if (!program.HasExited)
                    program.Kill(entireProcessTree: true);
            }

        }

        [Test]
        public async Task Commands_ChangeLoginsAndMounts()
        {

            await using var instance = New(Settings(UseTLS: false));

            var cli = new MimirCLI(instance);

            async Task<String> Run(params String[] Words)
            {
                org.GraphDefined.Vanaheimr.CLI.ICLICommand runner = Words[0] switch {
                    UserCommand.CommandName   => new UserCommand  (cli),
                    MountCommand.CommandName  => new MountCommand (cli),
                    LsCommand.CommandName     => new LsCommand    (cli),
                    LogCommand.CommandName    => new LogCommand   (cli),
                    _                         => new StatusCommand(cli)
                };
                return String.Join("\n", await runner.Execute(Words, CancellationToken.None));
            }

            Assert.That(await Run("user", "add", "alice", "alices-password"), Does.Contain("'alice'"));
            Assert.That(instance.Accounts.Authenticate("alice", "alices-password"), Is.Not.Null);

            Assert.That(await Run("user", "add", "Bad Name"), Does.Not.Contain("password"));
            Assert.That(await Run("user", "groups", "alice", "family"), Does.Contain("@family"));

            Assert.That(await Run("user", "quota", "alice", "1.5G"),  Does.Contain("may keep 1.5 GiB").And.Contain("keeps 0 bytes"));
            Assert.That(instance.Accounts.Find("alice")!.Quota,       Is.EqualTo(1536L * 1024 * 1024));
            Assert.That(await Run("user", "list"),                    Does.Contain("quota 1.5 GiB"));
            Assert.That(await Run("user", "quota", "alice", "lots"),  Does.Contain("no size"));
            Assert.That(await Run("user", "quota", "alice", "none"),  Does.Contain("as much"));
            Assert.That(instance.Accounts.Find("alice")!.Quota,       Is.Null);
            Assert.That(await Run("user", "quota", "nobody"),         Does.Contain("no login"));

            var team = Path.Combine(directory, "team");
            Directory.CreateDirectory(team);

            Assert.That(await Run("mount", "add",   "/team", team),                Does.Contain("for nobody yet"));
            Assert.That(await Run("ls", "alice"),                                  Does.Not.Contain("team"));
            Assert.That(await Run("mount", "grant", "/team", "@family", "rw"),     Does.Contain("@family:rw"));
            Assert.That(await Run("ls", "alice"),                                  Does.Contain("team/"));
            Assert.That(await Run("mount", "grant", "/team", "@family", "maybe"),  Does.Contain("no access"));
            Assert.That(await Run("mount", "add",   "/home/x", team),              Does.Contain("home"));

            Assert.That(new MountTable(instance.Settings.MountsFilePath).Find(VirtualPath.Parse("/team"))!.Grants.Single().ToString(), Is.EqualTo("@family:rw"));

            Assert.That(await Run("log", "debug"), Does.Contain("debug"));
            Assert.That(instance.Logger.MinimumLevel, Is.EqualTo(LogLevel.Debug));
            instance.Logger.MinimumLevel = null;

            Assert.That(await Run("user", "remove", "alice"), Does.Contain("Removed"));
            Assert.That(await Run("ls", "alice"),             Does.Contain("no login"));

        }

        [Test]
        public async Task WhatWasRemoved_IsBroughtBack_OnTheConsole()
        {

            await using var instance = New(Settings(UseTLS: false));

            var cli = new MimirCLI(instance);

            async Task<String> Run(params String[] Arguments)
                => String.Join("\n", await new TrashCommand(cli).Execute([ "trash", .. Arguments ], CancellationToken.None));

            instance.Accounts.Add("alice", null);

            var view  = instance.FileSystem.For(instance.Accounts.Find("alice")!);
            var path  = VirtualPath.Parse("/shared/plan.txt");

            foreach (var text in new[] { "one", "two" })
                await view.WriteAsync(path, new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), Overwrite: true);

            var version = (await view.VersionsAsync(path)).Single().Item.Id;

            Assert.That(await Run("alice", "versions", "/shared/plan.txt"),          Does.Contain(version));
            Assert.That(await Run("alice", "restore", "/shared/plan.txt", version),  Does.Contain("is what it was then"));

            await view.DeleteAsync(path, Recursive: false);

            var id = (await view.TrashAsync(VirtualPath.Root)).Single().Item.Id;

            Assert.That(await Run("alice"),                       Does.Contain($"{id}  ").And.Contain("/shared/plan.txt"));
            Assert.That(await Run("alice", "restore", id),        Is.EqualTo("/shared/plan.txt is back."));
            Assert.That(await Run("alice", "restore", id),        Does.StartWith("NotFound"));

            await view.DeleteAsync(path, Recursive: false);

            Assert.That(await Run("alice", "empty"),              Does.StartWith("1 thing(s)"));
            Assert.That(await Run("alice"),                       Does.Contain("is empty"));
            Assert.That(await Run("nobody"),                      Does.Contain("no login"));
            Assert.That(await Run("alice", "nonsense"),           Does.StartWith("Usage"));

        }

        [Test]
        public async Task SharedLinks_AreMade_Used_AndTakenBack()
        {

            await using var instance = New(Settings(UseTLS: false));
            await instance.Start();

            instance.Accounts.Add("alice", "alices-password");
            instance.Accounts.Add("bob",   "bobs-password");

            var shared = Path.Combine(instance.Settings.DataDirectory, Configuration.SharedMountDirectory);
            File.WriteAllText(Path.Combine(shared, "plan.txt"), "the plan");

            var cli = new MimirCLI(instance);

            async Task<String> Run(params String[] Words)
            {
                org.GraphDefined.Vanaheimr.CLI.ICLICommand runner = Words[0] switch {
                    ShareCommand.CommandName  => new ShareCommand (cli),
                    UserCommand.CommandName   => new UserCommand  (cli),
                    _                         => new StatusCommand(cli)
                };
                return String.Join("\n", await runner.Execute(Words, CancellationToken.None));
            }

            Assert.That(await Run("share"),                                        Does.Contain("No shared links"));
            Assert.That(await Run("share", "add", "nobody", "/shared/plan.txt"),   Does.Contain("no login 'nobody'"));
            Assert.That(await Run("share", "add", "alice", "/",  "3"),             Does.Contain("may not share"));
            Assert.That(await Run("share", "add", "alice", "/shared/plan.txt", "soon"), Does.Contain("no number of days"));
            Assert.That(await Run("share", "add", "alice", "/shared/no-such.txt"), Does.Contain("cannot share"));

            var made  = await Run("share", "add", "alice", "/shared/plan.txt");
            var link  = made.Split('\n')[0];

            Assert.That(link,  Does.StartWith($"{instance.URL}s/"));
            Assert.That(made,  Does.Contain("shown this once"));

            var share = instance.Shares.All.Single();

            Assert.That(share.Expires, Is.EqualTo(DateTimeOffset.UtcNow.AddDays(7)).Within(TimeSpan.FromMinutes(1)), "7 days unless told otherwise");
            Assert.That(File.ReadAllText(instance.Settings.SharesFilePath), Does.Not.Contain(link[(link.LastIndexOf('/') + 1)..]));

            using (var client = new HttpClient { BaseAddress = new Uri(instance.URL) })
            {
                var token = link[(link.LastIndexOf('/') + 1)..];
                Assert.That(await client.GetStringAsync($"api/v1/shared/{token}/files"), Is.EqualTo("the plan"));
            }

            var list = await Run("share", "list");

            Assert.That(list, Does.Contain(share.Id));
            Assert.That(list, Does.Contain("/shared/plan.txt"));
            Assert.That(await Run("status"), Does.Contain("1 shared link(s)"));

            Assert.That(await Run("share", "add", "bob", "/shared/plan.txt", "never", "a-password"), Does.Contain("until it is taken back, with the password"));
            Assert.That(instance.Shares.Of("bob").Single().HasPassword, Is.True);

            Assert.That(await Run("share", "remove", share.Id),  Does.Contain("works no more"));
            Assert.That(await Run("share", "remove", share.Id),  Does.Contain("no shared link"));

            Assert.That(await Run("user", "remove", "bob"),      Does.Contain("its 1 shared link(s)"));
            Assert.That(instance.Shares.All,                     Is.Empty);

        }

        [Test]
        public async Task WebDAV_Answers_AndItsLocksAreListedAndEnded()
        {

            await using var instance = New(Settings(UseTLS: false));
            await instance.Start();

            instance.Accounts.Add("alice", "alices-password");

            Assert.That(String.Join("\n", Banner.Lines(instance)), Does.Contain($"{instance.URL}dav/"));

            using var client = new HttpClient { BaseAddress = new Uri(instance.URL) };
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("alice:alices-password")));

            using (var put = await client.PutAsync("dav/shared/notes.txt", new StringContent("notes")))
                Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Created));

            using (var locked = await client.SendAsync(new HttpRequestMessage(new HttpMethod("LOCK"), "dav/shared/notes.txt") {
                                                           Content = new StringContent("<d:lockinfo xmlns:d=\"DAV:\"><d:lockscope><d:exclusive/></d:lockscope><d:locktype><d:write/></d:locktype></d:lockinfo>",
                                                                                       System.Text.Encoding.UTF8, "application/xml")
                                                       }))
                Assert.That(locked.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var cli    = new MimirCLI(instance);
            var locks  = new LocksCommand(cli);
            var held   = instance.FileSystem.Locks.All.Single();
            var id     = held.Token["urn:uuid:".Length..][..LocksCommand.ShortLength];

            Assert.That(String.Join("\n", await locks.Execute([ "locks" ], CancellationToken.None)),                Does.Contain(id).And.Contain("/shared/notes.txt"));
            Assert.That(String.Join("\n", await new StatusCommand(cli).Execute([ "status" ], CancellationToken.None)), Does.Contain("1 WebDAV lock(s)"));

            using (var refused = await client.PutAsync("dav/shared/notes.txt", new StringContent("again")))
                Assert.That((Int32) refused.StatusCode, Is.EqualTo(423));

            Assert.That(String.Join("\n", await locks.Execute([ "locks", "remove", "abc" ], CancellationToken.None)), Does.Contain("no lock"));
            Assert.That(String.Join("\n", await locks.Execute([ "locks", "remove", id ],    CancellationToken.None)), Does.Contain("Ended the lock"));

            using (var free = await client.PutAsync("dav/shared/notes.txt", new StringContent("again")))
                Assert.That(free.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));

            await instance.FileSystem.For(instance.Accounts.Find("alice")!).LockAsync(VirtualPath.Parse("/shared/notes.txt"), Exclusive: true, Infinite: false, Owner: null, Timeout: TimeSpan.FromMinutes(5));

            Assert.That(String.Join("\n", await new UserCommand(cli).Execute([ "user", "remove", "alice" ], CancellationToken.None)), Does.Contain("its 1 WebDAV lock(s)"));
            Assert.That(instance.FileSystem.Locks.All, Is.Empty);

        }

        [Test]
        public async Task PeerCommands_PairTwoServers_ThatThenReplicate()
        {

            ServerSettings SettingsIn(String Name)

                => new () {
                       ConfigDirectory  = Path.Combine(directory, Name, "config"),
                       DataDirectory    = Path.Combine(directory, Name, "data"),
                       WebListenAddress = "localhost",
                       WebPort          = 0,
                       SSHEnabled       = false,
                       UseTLS           = false,
                       ConsoleLogLevel  = null,
                       Service          = Systemd.SystemdService.None
                   };

            await using var a = New(SettingsIn("a"));
            await a.Start();

            // Founded later: its first login gives way to the one of a.
            await Task.Delay(50);

            await using var b = New(SettingsIn("b"));
            await b.Start();

            static async Task<String> Peer(MimirInstance Instance, params String[] Words)
                => String.Join("\n", await new PeerCommand(new MimirCLI(Instance)).Execute([ "peer", .. Words ], CancellationToken.None));

            Assert.That(await Peer(a), Does.Contain(a.Replication.NodeId).And.Contain("replicates with nobody"));

            var added  = await Peer(a, "add", "b", b.URL);
            var secret = added.Split('\n').Single(line => line.TrimStart().StartsWith("peer add <name of this server>")).Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];

            Assert.That(added,  Does.Contain("is a peer now").And.Contain("plain HTTP"));
            Assert.That(Peers.IsSecret(secret), Is.True, added);

            Assert.That(await Peer(b, "add", "a", a.URL, secret), Does.Contain("is a peer now").And.Not.Contain("shown only now"));

            var admin = a.FileSystem.For(a.Accounts.Find(Configuration.FirstAccountName)!);
            await admin.WriteAsync(VirtualPath.Parse(Configuration.SharedMountPath + "/hello.txt"), new MemoryStream("from a"u8.ToArray()), Overwrite: false);

            // What a has is in its journal only once its worker recorded it -
            // its first login, the file: 'peer sync' on b waits for b's, not a's.
            await a.Replication.SettleAsync();

            Assert.That(await Peer(b, "sync"), Does.Contain("change(s) of the peers applied here").And.Contain(a.Replication.NodeId));

            Assert.That(File.ReadAllText(Path.Combine(b.FileSystem.ResolveDirectory(Configuration.SharedMountDirectory), "hello.txt")), Is.EqualTo("from a"));
            Assert.That(b.Accounts.Authenticate(Configuration.FirstAccountName, a.FirstAccountPassword!), Is.Not.Null, "the first login of the server founded first counts on both");

            Assert.That(await Peer(b, "remove", "a"), Does.Contain("no peer any more"));
            Assert.That(await Peer(b, "remove", "a"), Does.Contain("There is no peer"));

        }

    }

}
