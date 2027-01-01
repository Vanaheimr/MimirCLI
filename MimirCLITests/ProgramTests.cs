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

using System.Net.Sockets;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Tests
{

    /// <summary>
    /// The switches: what each changes, and what is refused with exit code 2.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class ProgramTests
    {

        private TextWriter  originalError = null!;
        private TextWriter  originalOut   = null!;
        private StringWriter error        = null!;
        private StringWriter output       = null!;

        [SetUp]
        public void CaptureConsole()
        {
            originalError  = Console.Error;
            originalOut    = Console.Out;
            error          = new StringWriter();
            output         = new StringWriter();
            Console.SetError(error);
            Console.SetOut(output);
        }

        [TearDown]
        public void RestoreConsole()
        {
            Console.SetError(originalError);
            Console.SetOut(originalOut);
            error.Dispose();
            output.Dispose();
        }


        [Test]
        public void NoSwitches_KeepTheDefaults()
        {

            var settings = new ServerSettings();

            Assert.That(Program.Parse([], settings), Is.Null);
            Assert.That(settings.WebPort,          Is.EqualTo(Configuration.WebPort));
            Assert.That(settings.WebListenAddress, Is.EqualTo("localhost"), "nothing reached from elsewhere before a switch says so");
            Assert.That(settings.UseTLS,           Is.EqualTo(Configuration.UseTLS));
            Assert.That(settings.Hostname,         Is.EqualTo(Configuration.Hostname));
            Assert.That(settings.ConsoleLogLevel,  Is.EqualTo(LogLevel.Info));
            Assert.That(settings.SSHEnabled,       Is.EqualTo(Configuration.EnableSSH));
            Assert.That(settings.SSHPort,          Is.EqualTo(Configuration.SSHPort));
            Assert.That(settings.SSHListenAddress, Is.EqualTo(Configuration.SSHListenAddress));

        }

        [Test]
        public void SSHSwitches_ChangeTheirSetting()
        {

            var settings = new ServerSettings();

            Assert.That(Program.Parse([ "--ssh-port",          "0",
                                        "--web-port",          "0",
                                        "--ssh-listen",        "any",
                                        "--authorize-ssh-key", "admin=admin.pub" ], settings), Is.Null);

            Assert.That(settings.SSHPort,           Is.EqualTo(0));
            Assert.That(settings.WebPort,           Is.EqualTo(0), "two ports the system picks are two different ones");
            Assert.That(settings.SSHListenAddress,  Is.EqualTo("any"));
            Assert.That(settings.AuthorizeSSHKeys,  Is.EqualTo(new[] { ("admin", "admin.pub") }));

            var without = new ServerSettings();

            Assert.That(Program.Parse([ "--no-ssh" ], without), Is.Null);
            Assert.That(without.SSHEnabled, Is.False);

        }

        [Test]
        public void SystemdUnit_IsWritten_AndNothingStarted()
        {

            Assert.That(Program.Parse([ "--systemd-unit", "--hostname", "files.example.org", "--authorize-ssh-key", "admin=key.pub" ], new ServerSettings()), Is.EqualTo(0));

            var unit = output.ToString();

            Assert.Multiple(() => {
                Assert.That(unit, Does.Contain("Type=notify"));
                Assert.That(unit, Does.Contain("DynamicUser=yes"));
                Assert.That(unit, Does.Contain("StateDirectory=mimir"));
                Assert.That(unit, Does.Contain("--config /var/lib/mimir/config"));
                Assert.That(unit, Does.Contain("--data /var/lib/mimir/data"));
                Assert.That(unit, Does.Contain("admin=").And.Not.Contain("admin=key.pub"), "a key file named from here, made absolute");
                Assert.That(unit, Does.Contain("--hostname files.example.org"));
                Assert.That(unit.Split('\n').Single(line => line.StartsWith("ExecStart=")), Does.Not.Contain("--systemd-unit"));
                Assert.That(unit.ReplaceLineEndings("\n"), Does.Contain("CapabilityBoundingSet=\n"), "no capability for 8443 and 8022");
                Assert.That(unit, Does.Contain("listens on localhost only: --web-listen any lets other machines in"));
            });

            output.GetStringBuilder().Clear();

            Assert.That(Program.Parse([ "--systemd-unit", "--web-listen", "any" ], new ServerSettings()), Is.EqualTo(0));
            Assert.That(output.ToString(), Does.Contain("--web-listen any").And.Not.Contain("localhost only"));

        }

        [Test]
        public void Switches_ChangeTheirSetting()
        {

            var settings = new ServerSettings();
            var config   = Path.Combine(Path.GetTempPath(), "mimir-config");

            Assert.That(Program.Parse([ "--hostname", "Files.Example.COM.",
                                        "--name",     "Family files",
                                        "--web-port",   "443",
                                        "--web-listen", "192.0.2.7",
                                        "--config",   config,
                                        "--no-tls",
                                        "--quiet" ], settings), Is.Null);

            Assert.That(settings.Hostname,         Is.EqualTo("files.example.com"));
            Assert.That(settings.ServerName,       Is.EqualTo("Family files"));
            Assert.That(settings.WebPort,          Is.EqualTo(443));
            Assert.That(settings.WebListenAddress, Is.EqualTo("192.0.2.7"));
            Assert.That(settings.ConfigDirectory,  Is.EqualTo(Path.GetFullPath(config)));
            Assert.That(settings.UsersFilePath,    Is.EqualTo(Path.Combine(Path.GetFullPath(config), "users.json")));
            Assert.That(settings.UseTLS,           Is.False);
            Assert.That(settings.ConsoleLogLevel,  Is.EqualTo(LogLevel.Warning));

        }

        [TestCase("debug",   LogLevel.Debug)]
        [TestCase("WARNING", LogLevel.Warning)]
        [TestCase("off",     null)]
        public void LogLevel_IsParsed(String Text, LogLevel? Expected)
        {

            var settings = new ServerSettings();

            Assert.That(Program.Parse([ "--log-level", Text ], settings), Is.Null);
            Assert.That(settings.ConsoleLogLevel, Is.EqualTo(Expected));

        }

        [TestCase("--web-port")]
        [TestCase("--web-port", "65536")]
        [TestCase("--web-port", "-1")]
        [TestCase("--web-port", "http")]
        [TestCase("--web-listen", "everywhere")]
        [TestCase("--port", "443")]
        [TestCase("--listen", "any")]
        [TestCase("--ssh-listen", "everywhere")]
        [TestCase("--ssh-port", "22x")]
        [TestCase("--authorize-ssh-key", "admin")]
        [TestCase("--authorize-ssh-key", "Admin=key.pub")]
        [TestCase("--authorize-ssh-key", "admin=")]
        [TestCase("--no-ssh", "--authorize-ssh-key", "admin=key.pub")]
        [TestCase("--web-port", "8022", "--ssh-port", "8022")]
        [TestCase("--log-level", "loud")]
        [TestCase("--keep-versions", "forever")]
        [TestCase("--keep-versions", "-1")]
        [TestCase("--keep-versions", "NaN")]
        [TestCase("--keep-removals", "never")]
        [TestCase("--keep-removals", "29")]
        [TestCase("--keep-removals", "-1")]
        [TestCase("--keep-removals", "NaN")]
        [TestCase("--keep-removals")]
        [TestCase("--passkey-domain", "10.0.0.1")]
        [TestCase("--passkey-domain", "example.org")]
        [TestCase("--certificate", "no-such-file.pfx")]
        [TestCase("--frontend", "no-such-directory")]
        [TestCase("--hostname", "--web-port")]
        [TestCase("--unknown")]
        public void Nonsense_EndsWith2(params String[] Arguments)
        {

            Assert.That(Program.Parse(Arguments, new ServerSettings()), Is.EqualTo(2));
            Assert.That(error.ToString(), Is.Not.Empty);

        }

        [Test]
        public void KeepRemovals_IsAYear_OrMore_OrLess_OrForever()
        {

            var settings = new ServerSettings();
            Assert.That(settings.KeepRemovalsDays, Is.EqualTo(365));

            Assert.That(Program.Parse([ "--keep-removals", "30" ],      settings), Is.Null);
            Assert.That(settings.KeepRemovalsDays, Is.EqualTo(30));

            Assert.That(Program.Parse([ "--keep-removals", "forever" ], settings), Is.Null);
            Assert.That(settings.KeepRemovalsDays, Is.Null);

        }

        /// <summary>
        /// Somebody has the port on every address, and for themselves: Windows says
        /// "access denied" of that, and not that the port is taken.
        /// </summary>
        [TestCase("web")]
        [TestCase("ssh")]
        public async Task APortSomebodyHas_IsSaidToBeInUse_AndNotToNeedPrivileges(String Which)
        {

            var root            = Directory.CreateTempSubdirectory("mimir-port-").FullName;

            using var somebody  = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

            if (OperatingSystem.IsWindows())
                somebody.ExclusiveAddressUse = true;

            somebody.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0));
            somebody.Listen();

            var port            = ((System.Net.IPEndPoint) somebody.LocalEndPoint!).Port.ToString();

            try
            {

                var exitCode = await Program.Main([ "--config",   Path.Combine(root, "config"),
                                                    "--data",     Path.Combine(root, "data"),
                                                    "--web-port", Which == "web" ? port : "0",
                                                    "--ssh-port", Which == "ssh" ? port : "0",
                                                    "--quiet" ]).WaitAsync(TimeSpan.FromMinutes(1));

                var said     = error.ToString().ReplaceLineEndings(" ");

                Assert.Multiple(() => {
                    Assert.That(exitCode, Is.EqualTo(1));
                    Assert.That(said,     Does.Contain($"the {(Which == "web" ? "web" : "SSH")} port {port} is in use already"));
                    Assert.That(said,     Does.Contain($"--{Which}-port chooses another"));
                    Assert.That(said,     Does.Not.Contain("privileges"));
                });

            }
            finally
            {
                Directory.Delete(root, true);
            }

        }

        [Test]
        public void NoTLS_AndACertificate_Contradict()
        {

            var file = Path.GetTempFileName();

            try
            {
                Assert.That(Program.Parse([ "--certificate", file, "--no-tls" ], new ServerSettings()), Is.EqualTo(2));
            }
            finally
            {
                File.Delete(file);
            }

        }

        [TestCase("-h")]
        [TestCase("--help")]
        [TestCase("--version")]
        public void HelpAndVersion_EndWith0(String Switch)
        {
            Assert.That(Program.Parse([ Switch ], new ServerSettings()), Is.EqualTo(0));
        }

        [Test]
        public void Usage_KeepsTo80Columns()
        {

            var lines = Usage.Lines().ToArray();

            Assert.That(lines, Is.Not.Empty);
            Assert.That(lines.Where(line => line.Length > Usage.Width), Is.Empty);
            Assert.That(String.Join("\n", lines), Does.Contain("--no-tls"));

        }

        [TestCase("any",        true)]
        [TestCase("localhost",  true)]
        [TestCase("::1",        true)]
        [TestCase("10.0.0.1",   true)]
        [TestCase("10.0.0",     false)]
        [TestCase("host.name",  false)]
        public void ListenAddress_IsUnderstood(String Text, Boolean Understood)
        {
            Assert.That(MimirInstance.ListenAddress(Text) is not null, Is.EqualTo(Understood));
        }

        [TestCase("localhost",  true)]
        [TestCase("LocalHost",  true)]
        [TestCase("127.0.0.1",  true)]
        [TestCase("127.0.0.2",  true)]
        [TestCase("::1",        true)]
        [TestCase("[::1]",      true)]
        [TestCase("any",        false)]
        [TestCase("0.0.0.0",    false)]
        [TestCase("::",         false)]
        [TestCase("192.0.2.7",  false)]
        [TestCase("10.0.0",     false)]
        public void IsLoopbackOnly_LetsInThisMachineAlone(String Text, Boolean LoopbackOnly)
        {
            Assert.That(MimirInstance.IsLoopbackOnly(Text), Is.EqualTo(LoopbackOnly));
        }

        [TestCase("localhost",  "files.example.org",  "127.0.0.1")]
        [TestCase("any",        "files.example.org",  "files.example.org")]
        [TestCase("ANY",        "files.example.org",  "files.example.org")]
        [TestCase("any",        "localhost",          "127.0.0.1")]
        [TestCase("192.0.2.7",  "files.example.org",  "192.0.2.7")]
        public void SSHHost_IsTheHostname_WhenSSHListensOnEveryAddress(String Listen, String Hostname, String Expected)
        {
            Assert.That(MimirInstance.SSHHost(new ServerSettings { SSHListenAddress = Listen, Hostname = Hostname }), Is.EqualTo(Expected));
        }

        [Test]
        public void MadeUpPasswords_AreLongAndDifferent()
        {

            var passwords = Enumerable.Range(0, 20).Select(_ => MimirInstance.MakeUpPassword()).ToArray();

            Assert.That(passwords.Distinct().Count(), Is.EqualTo(20));
            Assert.That(passwords.All(password => password.Length >= 16), Is.True);

        }

    }

}
