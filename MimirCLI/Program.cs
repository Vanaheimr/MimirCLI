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

using System.Globalization;
using System.Net.Sockets;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// One file server, with a prompt, until 'quit', Ctrl+C or SIGTERM.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every default lives in <see cref="Configuration"/>; a switch changes one
    /// for this start and is written nowhere. What the first start needs and
    /// does not find - a login, a mount, a TLS certificate - it makes, into the
    /// repository's config/ folder, so a fresh clone runs with a single
    /// "dotnet run".
    /// </para>
    /// <para>
    /// What the server is and does lives in Mimir. What is here is the wiring
    /// (<see cref="MimirInstance"/>), the words for it - the switches, the
    /// banner - and the commands the prompt understands, one file each in
    /// CLI/CLICommands.
    /// </para>
    /// <para>
    /// Exit codes: 0 after a stop that was asked for, 1 when the server could
    /// not start, 2 when the switches made no sense.
    /// </para>
    /// </remarks>
    public static class Program
    {

        #region Main(Arguments)

        public static async Task<Int32> Main(String[] Arguments)
        {

            Console.OutputEncoding = System.Text.Encoding.UTF8;

            #region Switches

            var settings = new ServerSettings();

            if (Parse(Arguments, settings) is Int32 exitCode)
                return exitCode;

            #endregion

            #region The server

            var logger = new CLILogger(settings.ConsoleLogLevel);

            // Made inside the try as well: what fails while the server is put
            // together - before it starts - is said and ends with 1 like any
            // other start that failed, rather than as an unhandled exception.
            MimirInstance? created = null;

            try
            {
                created = new MimirInstance(settings, logger);
                await created.Start();
            }
            catch (Exception e)
            {

                Console.Error.WriteLine();

                Usage.Say(Console.Error, e switch {

                    SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }
                        => $"The file server could not start: {(created?.Server is null ? $"the web port {settings.WebPort}" : $"the SSH port {settings.SSHPort}")} is in use already. " +
                           $"Another instance? {(created?.Server is null ? "--web-port" : "--ssh-port")} chooses another.",

                    // Windows has no ports that need privileges. It says this of a port that
                    // somebody has for themselves on every address, and of one it has set aside.
                    SocketException { SocketErrorCode: SocketError.AccessDenied } when OperatingSystem.IsWindows()
                        => $"The file server could not start: {(created?.Server is null ? $"the web port {settings.WebPort}" : $"the SSH port {settings.SSHPort}")} is in use already, or Windows has set it aside: " +
                           $"\"netsh interface ipv4 show excludedportrange tcp\" shows those. {(created?.Server is null ? "--web-port" : "--ssh-port")} chooses another.",

                    SocketException { SocketErrorCode: SocketError.AccessDenied }
                        => $"The file server could not start: it may not bind port {(created?.Server is null ? settings.WebPort : settings.SSHPort)}. Ports below 1024 need privileges: " +
                            "CAP_NET_BIND_SERVICE on Linux, or a port-forward.",

                    System.Security.Cryptography.CryptographicException
                        => $"The file server could not start: its certificate could not be read - {e.Message} " +
                            "Is --certificate-password (or Configuration.CertificatePassword) the file's?",

                    InvalidDataException
                        => $"The file server could not start: {e.Message}",

                    _   => $"The file server could not start: {e.Message}"

                });

                if (settings.ConsoleLogLevel == LogLevel.Debug)
                    Console.Error.WriteLine(e);

                if (created is not null)
                    await created.DisposeAsync();

                return 1;

            }

            await using var server = created;

            #endregion

            #region What somebody who just started this needs to know

            foreach (var line in Banner.Lines(server))
                Console.WriteLine(line);

            #endregion

            #region The command line, until 'quit', Ctrl+C or SIGTERM

            await new MimirCLI(server).RunUntilStopped();

            logger.Log(LogLevel.Info, "Shutdown requested...");

            #endregion

            return 0;

        }

        #endregion


        #region (internal static) Parse(Arguments, Settings)

        /// <summary>
        /// What the switches said, into the given settings. Null to go on, or the
        /// exit code to end with - after -h or --version, or a switch that made
        /// no sense.
        /// </summary>
        internal static Int32? Parse(String[]        Arguments,
                                     ServerSettings  Settings)
        {

            var     systemdUnit         = false;
            String? acmeDirectoryGiven  = null;

            for (var i = 0; i < Arguments.Length; i++)
            {

                var flag = Arguments[i];

                switch (flag)
                {

                    case "-h":
                    case "--help":
                    case "-?":
                    case "/?":
                        foreach (var line in Usage.Lines())
                            Console.WriteLine(line);
                        return 0;

                    case "--version":
                        foreach (var line in MimirInstance.BuiltFrom())
                            Console.WriteLine(line);
                        return 0;

                    case "--systemd-unit":
                        systemdUnit = true;
                        break;

                    #region Who it is

                    case "--hostname":
                        if (Value(Arguments, ref i, flag, "a hostname") is not String hostname)
                            return 2;
                        Settings.Hostname = hostname.TrimEnd('.').ToLowerInvariant();
                        break;

                    case "--name":
                        if (Value(Arguments, ref i, flag, "a name") is not String name)
                            return 2;
                        Settings.ServerName = name;
                        break;

                    #endregion

                    #region Where it listens

                    case "--web-port":
                        if (Port(Arguments, ref i, flag) is not UInt16 port)
                            return 2;
                        Settings.WebPort = port;
                        break;

                    case "--web-listen":
                        if (Value(Arguments, ref i, flag, "an IP address, 'any' or 'localhost'") is not String listen)
                            return 2;
                        if (MimirInstance.ListenAddress(listen) is null)
                        {
                            Usage.Say(Console.Error, $"{flag}: '{listen}' is no address. 'localhost' for this machine only, " +
                                                     "'any' for every IPv4 and IPv6 address, or one IPv4 or IPv6 address.");
                            return 2;
                        }
                        Settings.WebListenAddress = listen;
                        break;

                    #endregion

                    #region In the browser

                    case "--passkey-domain":
                        if (Value(Arguments, ref i, flag, "a domain") is not String passkeyDomain)
                            return 2;
                        passkeyDomain = passkeyDomain.Trim('.').ToLowerInvariant();
                        if (Uri.CheckHostName(passkeyDomain) != UriHostNameType.Dns)
                        {
                            Usage.Say(Console.Error, $"{flag}: '{passkeyDomain}' is no domain. Passkeys are for a name, not for an address.");
                            return 2;
                        }
                        Settings.PasskeyDomain = passkeyDomain;
                        break;

                    case "--no-web-admin":
                        Settings.WebAdministration = false;
                        break;

                    #endregion

                    #region The command line over SSH

                    case "--ssh-port":
                        if (Port(Arguments, ref i, flag) is not UInt16 sshPort)
                            return 2;
                        Settings.SSHPort = sshPort;
                        break;

                    case "--ssh-listen":
                        if (Value(Arguments, ref i, flag, "an IP address, 'any' or 'localhost'") is not String sshListen)
                            return 2;
                        if (MimirInstance.SSHListenAddress(sshListen) is null)
                        {
                            Usage.Say(Console.Error, $"{flag}: '{sshListen}' is no address. 'localhost' for this machine only, " +
                                                     "'any' for every IPv4 and IPv6 address, or one IPv4 or IPv6 address.");
                            return 2;
                        }
                        Settings.SSHListenAddress = sshListen;
                        break;

                    case "--no-ssh":
                        Settings.SSHEnabled = false;
                        break;

                    case "--authorize-ssh-key":
                        if (Value(Arguments, ref i, flag, "<login>=<file.pub>") is not String authorize)
                            return 2;
                        var equals = authorize.IndexOf('=');
                        if (equals <= 0 || equals == authorize.Length - 1 || !Accounts.IsName(authorize[..equals], out _))
                        {
                            Usage.Say(Console.Error, $"{flag} wants <login>=<file.pub>, a login being lower-case letters, digits, '.', '-' and '_'; got '{authorize}'.");
                            return 2;
                        }
                        Settings.AuthorizeSSHKeys.Add((authorize[..equals], authorize[(equals + 1)..]));
                        break;

                    #endregion

                    #region TLS

                    case "--certificate":
                        if (Value(Arguments, ref i, flag, "a PKCS#12 file") is not String certificate)
                            return 2;
                        if (!File.Exists(certificate))
                        {
                            Usage.Say(Console.Error, $"{flag}: there is no file '{certificate}'.");
                            return 2;
                        }
                        Settings.CertificatePath = certificate;
                        break;

                    case "--certificate-password":
                        if (Value(Arguments, ref i, flag, "a password") is not String certificatePassword)
                            return 2;
                        Settings.CertificatePassword = certificatePassword;
                        break;

                    case "--no-tls":
                        Settings.UseTLS = false;
                        break;

                    case "--acme":
                        if (Value(Arguments, ref i, flag, "an e-mail address") is not String contact)
                            return 2;
                        if (!IsMailAddress(contact))
                        {
                            Usage.Say(Console.Error, $"{flag}: '{contact}' is no e-mail address. The certificate authority writes there about the certificate.");
                            return 2;
                        }
                        Settings.AcmeContact = contact;
                        break;

                    case "--acme-staging":
                        acmeDirectoryGiven      = flag;
                        Settings.AcmeDirectoryURL = Hermod.ACME.ACMEClient.LetsEncryptStaging;
                        break;

                    case "--acme-directory":
                        if (Value(Arguments, ref i, flag, "the URL of a directory") is not String directoryURL)
                            return 2;
                        if (!Uri.TryCreate(directoryURL, UriKind.Absolute, out var acmeDirectory) ||
                            (acmeDirectory.Scheme != Uri.UriSchemeHttps && acmeDirectory.Scheme != Uri.UriSchemeHttp))
                        {
                            Usage.Say(Console.Error, $"{flag}: '{directoryURL}' is no URL of an ACME directory, such as {Hermod.ACME.ACMEClient.LetsEncrypt}.");
                            return 2;
                        }
                        acmeDirectoryGiven      = flag;
                        Settings.AcmeDirectoryURL = acmeDirectory;
                        break;

                    #endregion

                    #region Files

                    case "--config":
                        if (Value(Arguments, ref i, flag, "a directory") is not String configDirectory)
                            return 2;
                        Settings.ConfigDirectory = Path.GetFullPath(configDirectory);
                        break;

                    case "--data":
                        if (Value(Arguments, ref i, flag, "a directory") is not String dataDirectory)
                            return 2;
                        Settings.DataDirectory = Path.GetFullPath(dataDirectory);
                        break;

                    case "--keep-versions":
                        if (Value(Arguments, ref i, flag, "a number of days") is not String keepText)
                            return 2;
                        if (!Double.TryParse(keepText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var keepDays) ||
                            keepDays is not (>= 0 and <= 36_500))
                        {
                            Usage.Say(Console.Error, $"{flag}: '{keepText}' is no number of days. 0 keeps nothing.");
                            return 2;
                        }
                        Settings.KeepVersionsDays = keepDays;
                        break;

                    case "--keep-removals":
                        if (Value(Arguments, ref i, flag, "a number of days, or 'forever'") is not String removalsText)
                            return 2;
                        if (removalsText == "forever")
                        {
                            Settings.KeepRemovalsDays = null;
                            break;
                        }
                        if (!Double.TryParse(removalsText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var removalsDays) ||
                            removalsDays is not (>= Configuration.LeastKeepRemovalsDays and <= 36_500))
                        {
                            Usage.Say(Console.Error, $"{flag}: '{removalsText}' is neither 'forever' nor a number of days from {Configuration.LeastKeepRemovalsDays:0} on. " +
                                                     "A sync client that was away for longer does not learn what was removed.");
                            return 2;
                        }
                        Settings.KeepRemovalsDays = removalsDays;
                        break;

                    case "--frontend":
                        if (Value(Arguments, ref i, flag, "a directory") is not String frontend)
                            return 2;
                        if (!File.Exists(Path.Combine(frontend, "index.html")))
                        {
                            Usage.Say(Console.Error, $"{flag}: there is no index.html in '{frontend}'. Run 'npm run build' or 'npm run watch' in " +
                                                     "libs/Mimir/Frontend, and give its dist/ directory.");
                            return 2;
                        }
                        Settings.FrontendDirectory = Path.GetFullPath(frontend);
                        break;

                    #endregion

                    #region The console

                    case "--verbose":
                        Settings.ConsoleLogLevel = LogLevel.Debug;
                        break;

                    case "--quiet":
                        Settings.ConsoleLogLevel = LogLevel.Warning;
                        break;

                    case "--log-level":
                        if (Value(Arguments, ref i, flag, String.Join(", ", CLILogger.Levels)) is not String levelText)
                            return 2;
                        if (!CLILogger.TryParse(levelText, out var level))
                        {
                            Usage.Say(Console.Error, $"{flag}: '{levelText}' is no level. One of {String.Join(", ", CLILogger.Levels)}.");
                            return 2;
                        }
                        Settings.ConsoleLogLevel = level;
                        break;

                    #endregion

                    default:
                        Usage.Say(Console.Error, $"Unknown switch '{flag}'. -h lists them.");
                        return 2;

                }

            }

            if (!Settings.UseTLS && Settings.CertificatePath is not null)
            {
                Usage.Say(Console.Error, "--no-tls and --certificate contradict each other: a certificate is for TLS.");
                return 2;
            }

            if (acmeDirectoryGiven is not null && !Settings.UseAcme)
            {
                Usage.Say(Console.Error, $"{acmeDirectoryGiven} says where a certificate comes from, but not that one is to come: --acme <e-mail> as well.");
                return 2;
            }

            if (Settings.UseAcme && !Settings.UseTLS)
            {
                Usage.Say(Console.Error, "--no-tls and --acme contradict each other: a certificate is for TLS.");
                return 2;
            }

            if (Settings.UseAcme && Settings.CertificatePath is not null)
            {
                Usage.Say(Console.Error, "--certificate and --acme contradict each other: the certificate comes from the file, or from the certificate authority.");
                return 2;
            }

            if (Settings.PasskeyDomain is String forPasskeys && Settings.Hostname != forPasskeys && !Settings.Hostname.EndsWith($".{forPasskeys}", StringComparison.Ordinal))
            {
                Usage.Say(Console.Error, $"--passkey-domain {forPasskeys} is not a domain of this server: --hostname is '{Settings.Hostname}'.");
                return 2;
            }

            if (Settings.UseAcme && !IsPublicName(Settings.Hostname))
            {
                Usage.Say(Console.Error, $"--acme needs the public hostname the certificate is for: --hostname, not '{Settings.Hostname}'.");
                return 2;
            }

            if (Settings.UseAcme && MimirInstance.IsLoopbackOnly(Settings.WebListenAddress))
            {
                Usage.Say(Console.Error, $"--acme needs the web port reachable from outside: the certificate authority proves {Settings.Hostname} " +
                                         $"on it, and it listens on {Settings.WebListenAddress} only. '--web-listen any' lets other machines in.");
                return 2;
            }

            if (!Settings.SSHEnabled && Settings.AuthorizeSSHKeys.Count > 0)
            {
                Usage.Say(Console.Error, "--no-ssh and --authorize-ssh-key contradict each other: a key is for SSH.");
                return 2;
            }

            if (Settings.SSHEnabled && Settings.WebPort == Settings.SSHPort && Settings.WebPort != 0)
            {
                Usage.Say(Console.Error, $"The web and SSH ports have to differ: both are {Settings.WebPort}.");
                return 2;
            }

            // A unit instead of a start: written once every switch made sense,
            // with all of them on its ExecStart= line but its own.
            if (systemdUnit)
            {

                foreach (var line in Systemd.SystemdUnit.Service(Settings, [ .. Arguments.Where(argument => argument != "--systemd-unit") ]))
                    Console.WriteLine(line);

                return 0;

            }

            return null;

        }

        #endregion

        #region (private static) IsMailAddress(Text) / IsPublicName(Hostname)

        /// <summary>
        /// Whether the text is one e-mail address, as an ACME contact has to be:
        /// something before an @ and a domain after it, nothing between that a
        /// mailto: URL would carry further (RFC 8555, section 7.3).
        /// </summary>
        internal static Boolean IsMailAddress(String Text)
        {

            var at = Text.IndexOf('@');

            return at > 0 &&
                   at == Text.LastIndexOf('@') &&
                   at < Text.Length - 1 &&
                   Text[(at + 1)..].Contains('.') &&
                   !Text.Any(c => Char.IsWhiteSpace(c) || Char.IsControl(c) || c is ',' or '?' or '&' or '<' or '>' or '"');

        }

        /// <summary>
        /// Whether a certificate authority can prove the hostname: a name with
        /// a dot, neither localhost nor an IP address.
        /// </summary>
        internal static Boolean IsPublicName(String Hostname)

            => Hostname.Contains('.') &&
               !Hostname.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) &&
               !System.Net.IPAddress.TryParse(Hostname, out _);

        #endregion

        #region (private static) Value(Arguments, ref Index, Flag, What)

        /// <summary>
        /// The word after a switch, or null after saying that there is none.
        /// </summary>
        private static String? Value(String[]   Arguments,
                                     ref Int32  Index,
                                     String     Flag,
                                     String     What)
        {

            if (Index + 1 < Arguments.Length && !Arguments[Index + 1].StartsWith("--"))
                return Arguments[++Index];

            Usage.Say(Console.Error, $"{Flag} needs {What} after it.");
            return null;

        }

        #endregion

        #region (private static) Port(Arguments, ref Index, Flag)

        /// <summary>
        /// A TCP port after a switch, or null after saying why there is none.
        /// 0 is the operating system's choice - the banner says which it made.
        /// </summary>
        private static UInt16? Port(String[]   Arguments,
                                    ref Int32  Index,
                                    String     Flag)
        {

            if (Value(Arguments, ref Index, Flag, "a port") is not String text)
                return null;

            if (UInt16.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
                return port;

            Usage.Say(Console.Error, $"{Flag}: '{text}' is no TCP port - 1 to 65535, or 0 for one the system picks.");
            return null;

        }

        #endregion

    }

}
