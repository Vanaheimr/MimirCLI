/*
 * Copyright (c) 2010-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of Vanaheimr MimirCLI <https://www.github.com/Vanaheimr/MimirCLI>
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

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

        [SetUp]
        public void CaptureConsole()
        {
            originalError  = Console.Error;
            originalOut    = Console.Out;
            error          = new StringWriter();
            Console.SetError(error);
            Console.SetOut(new StringWriter());
        }

        [TearDown]
        public void RestoreConsole()
        {
            Console.SetError(originalError);
            Console.SetOut(originalOut);
            error.Dispose();
        }


        [Test]
        public void NoSwitches_KeepTheDefaults()
        {

            var settings = new ServerSettings();

            Assert.That(Program.Parse([], settings), Is.Null);
            Assert.That(settings.Port,             Is.EqualTo(Configuration.Port));
            Assert.That(settings.UseTLS,           Is.EqualTo(Configuration.UseTLS));
            Assert.That(settings.Hostname,         Is.EqualTo(Configuration.Hostname));
            Assert.That(settings.ConsoleLogLevel,  Is.EqualTo(LogLevel.Info));

        }

        [Test]
        public void Switches_ChangeTheirSetting()
        {

            var settings = new ServerSettings();
            var config   = Path.Combine(Path.GetTempPath(), "mimir-config");

            Assert.That(Program.Parse([ "--hostname", "Files.Example.COM.",
                                        "--name",     "Family files",
                                        "--port",     "443",
                                        "--listen",   "127.0.0.1",
                                        "--config",   config,
                                        "--no-tls",
                                        "--quiet" ], settings), Is.Null);

            Assert.That(settings.Hostname,         Is.EqualTo("files.example.com"));
            Assert.That(settings.ServerName,       Is.EqualTo("Family files"));
            Assert.That(settings.Port,             Is.EqualTo(443));
            Assert.That(settings.ListenAddress,    Is.EqualTo("127.0.0.1"));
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

        [TestCase("--port")]
        [TestCase("--port", "0")]
        [TestCase("--port", "65536")]
        [TestCase("--port", "-1")]
        [TestCase("--port", "http")]
        [TestCase("--listen", "everywhere")]
        [TestCase("--log-level", "loud")]
        [TestCase("--certificate", "no-such-file.pfx")]
        [TestCase("--frontend", "no-such-directory")]
        [TestCase("--hostname", "--port")]
        [TestCase("--unknown")]
        public void Nonsense_EndsWith2(params String[] Arguments)
        {

            Assert.That(Program.Parse(Arguments, new ServerSettings()), Is.EqualTo(2));
            Assert.That(error.ToString(), Is.Not.Empty);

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

        [Test]
        public void MadeUpPasswords_AreLongAndDifferent()
        {

            var passwords = Enumerable.Range(0, 20).Select(_ => MimirInstance.MakeUpPassword()).ToArray();

            Assert.That(passwords.Distinct().Count(), Is.EqualTo(20));
            Assert.That(passwords.All(password => password.Length >= 16), Is.True);

        }

    }

}
