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

using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Hermod.SSH;

using org.GraphDefined.Vanaheimr.Mimir.CLI.Systemd;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// One file server, put together from the settings: the logins, the
    /// mounts and the certificate from the configuration folder - made up on
    /// the first start where there are none - and the Mimir server on top.
    /// </summary>
    /// <remarks>
    /// Made in two steps: the constructor reads and generates, and
    /// <see cref="Start"/> binds the ports - HTTP(S), then SSH - and tells
    /// systemd, where it started this, that the server is ready.
    /// </remarks>
    public sealed class MimirInstance : IAsyncDisposable
    {

        #region Data

        /// <summary>
        /// The characters a made-up password is made of: none that look like
        /// another in a terminal's font, so that it can be typed off the screen.
        /// </summary>
        private const String passwordCharacters = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private readonly List<String> generated = [];

        #endregion

        #region Properties

        /// <summary>What this start runs with.</summary>
        public ServerSettings         Settings                  { get; }

        /// <summary>The log, on the console.</summary>
        public CLILogger              Logger                    { get; }

        /// <summary>The logins.</summary>
        public Accounts               Accounts                  { get; }

        /// <summary>The mounts.</summary>
        public MountTable             Mounts                    { get; }

        /// <summary>The virtual file system the logins and mounts make.</summary>
        public VirtualFileSystem      FileSystem                { get; }

        /// <summary>
        /// The TLS certificate of the file: the one given, or the self-signed one
        /// of the first start - which is shown, with ACME, until there is one
        /// from the certificate authority. Null without TLS.
        /// </summary>
        public X509Certificate2?      FileCertificate           { get; }

        /// <summary>The file that certificate was read from.</summary>
        public String?                CertificatePath           { get; }

        /// <summary>
        /// The certificate from the ACME certificate authority, renewed while the
        /// server runs; null without --acme.
        /// </summary>
        public AcmeCertificates?      Acme                      { get; }

        /// <summary>
        /// The TLS certificate the server shows now: the one from the ACME
        /// certificate authority where there is one, the one of the file
        /// otherwise. Null without TLS.
        /// </summary>
        public X509Certificate2?      Certificate
            => Acme?.Current?.Certificate ?? FileCertificate;

        /// <summary>Whether the certificate shown now is one this server made out to itself.</summary>
        public Boolean                CertificateSelfSigned
            => Certificate is X509Certificate2 certificate &&
               certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData);

        /// <summary>
        /// What this start made because it was not there: the certificate, the
        /// first login, the first mount, the SSH host key.
        /// </summary>
        public IReadOnlyList<String>  Generated
            => generated;

        /// <summary>
        /// The password of the login the first start made, to be shown once;
        /// null where no login was made.
        /// </summary>
        public String?                FirstAccountPassword      { get; }

        /// <summary>
        /// Where the first start under systemd put that password instead of the
        /// banner, which goes into the journal; null otherwise.
        /// </summary>
        public String?                FirstStartFile            { get; }

        /// <summary>
        /// Why the password could not be put there; null where it could.
        /// </summary>
        public String?                FirstStartFileProblem     { get; }

        /// <summary>The service systemd started this as, or none.</summary>
        public SystemdService         Service
            => Settings.Service ?? SystemdService.Current;

        /// <summary>The logins' SSH keys - kept with SSH off as well.</summary>
        public SshKeys                SSHKeys                   { get; }

        /// <summary>
        /// The logins' one-time password secrets.
        /// </summary>
        public TotpSecrets            Totp                      { get; }

        /// <summary>
        /// The logins' passkeys.
        /// </summary>
        public Passkeys               Passkeys                  { get; }

        /// <summary>The links for people without a login.</summary>
        public Shares                 Shares                    { get; }

        /// <summary>The replication with the other servers - which records what changes here even with none.</summary>
        public Replicator             Replication               { get; }

        /// <summary>The server, once it is started.</summary>
        public MimirServer?           Server                    { get; private set; }

        /// <summary>The command line over SSH, once it is started; null with SSH off.</summary>
        public MimirSshServer?        SSH                       { get; private set; }

        /// <summary>Where the command line is reached over SSH, as ssh is told it.</summary>
        public String                 SSHCommand
            => $"ssh -p {SSH?.Port ?? Settings.SSHPort} <login>@{SSHHost(Settings)}";

        /// <summary>Where the files are reached over SFTP, as sftp is told it.</summary>
        public String                 SFTPCommand
            => $"sftp -P {SSH?.Port ?? Settings.SSHPort} <login>@{SSHHost(Settings)}";

        /// <summary>When it was started.</summary>
        public DateTimeOffset         StartedAt                 { get; private set; }

        /// <summary>Where the frontend is in a browser.</summary>
        public String                 URL
            => $"{(Certificate is not null ? "https" : "http")}://{Settings.Hostname}:{Server?.Port ?? Settings.WebPort}/";

        #endregion

        #region Constructor(s)

        /// <summary>
        /// The server the settings describe, not started yet.
        /// </summary>
        /// <param name="Settings">What this start runs with.</param>
        /// <param name="Logger">The log.</param>
        public MimirInstance(ServerSettings  Settings,
                             CLILogger       Logger)
        {

            this.Settings  = Settings;
            this.Logger    = Logger;
            this.SSHKeys   = new SshKeys(Settings.SSHKeysDirectory);
            this.Totp      = new TotpSecrets(Settings.TotpDirectory);
            this.Passkeys  = new Passkeys(Settings.PasskeysDirectory);
            this.Shares    = new Shares(Settings.SharesFilePath);

            PrivateFiles.CreateDirectory(Settings.ConfigDirectory);
            PrivateFiles.CreateDirectory(Settings.DataDirectory);

            RestrictToOwner();

            #region The logins: one made up, where there are none

            Accounts = new Accounts(Settings.UsersFilePath);

            if (Accounts.Count == 0)
            {

                FirstAccountPassword = MakeUpPassword();

                Accounts.Add(Configuration.FirstAccountName, FirstAccountPassword, [ Configuration.AdminGroup ]);

                generated.Add($"the login '{Configuration.FirstAccountName}' (group @{Configuration.AdminGroup}) in {Settings.UsersFilePath}");

                // Under systemd the banner goes into the journal, which every
                // member of adm and systemd-journal reads, and which keeps it
                // for months: the password goes into a file of the service's.
                if (Service.IsService)
                {

                    var directory = Service.StateDirectory ?? Settings.ConfigDirectory;

                    try
                    {
                        FirstStartFile = Systemd.FirstStartFile.Write(directory,
                                                                      Configuration.FirstAccountName,
                                                                      FirstAccountPassword,
                                                                      URL,
                                                                      Settings.SSHEnabled ? Settings.SSHPort : null);
                    }
                    catch (Exception e)
                    {
                        FirstStartFileProblem = $"{Path.Combine(directory, Systemd.FirstStartFile.Name)}: {e.Message}";
                    }

                }

            }

            #endregion

            #region The mounts: one to share, where there is no file

            Mounts      = new MountTable(Settings.MountsFilePath);
            FileSystem  = new VirtualFileSystem(Settings.DataDirectory, Accounts, Mounts);

            FileSystem.Versions.KeepFor = TimeSpan.FromDays(Settings.KeepVersionsDays);

            if (!Mounts.FileExisted)
            {

                var directory = FileSystem.ResolveDirectory(Configuration.SharedMountDirectory);

                Directory.CreateDirectory(directory);

                Mounts.Add(VirtualPath.Parse(Configuration.SharedMountPath),
                           Configuration.SharedMountDirectory,
                           directory,
                           [ new MountGrant("*", Access.Write) ]);

                generated.Add($"the mount {Configuration.SharedMountPath} of {directory}, for every login to read and write, in {Settings.MountsFilePath}");

            }

            #endregion

            #region The replication

            Replication = new Replicator(FileSystem,
                                         SSHKeys,
                                         Shares,
                                         new ReplicationLog(Settings.ReplicationDirectory),
                                         new Peers(Settings.PeersFilePath),
                                         Logger,
                                         Totp:     Totp,
                                         Passkeys: Passkeys) {
                              KeepRemovals = Settings.KeepRemovalsDays is Double days ? TimeSpan.FromDays(days) : null
                          };

            #endregion

            #region The certificate: the one given, or one made up

            if (Settings.UseTLS)
            {

                if (Settings.CertificatePath is String given)
                {
                    CertificatePath  = Path.GetFullPath(given);
                    FileCertificate  = X509CertificateLoader.LoadPkcs12FromFile(CertificatePath, Settings.CertificatePassword);
                }

                else
                {

                    CertificatePath = Settings.GeneratedCertificatePath;

                    if (!File.Exists(CertificatePath))
                    {

                        using var created = CreateSelfSigned(Settings.Hostname);

                        PrivateFiles.Write(CertificatePath, created.Export(X509ContentType.Pfx, Settings.CertificatePassword));

                        generated.Add($"a self-signed TLS certificate for {Settings.Hostname} in {CertificatePath}");

                    }

                    FileCertificate = X509CertificateLoader.LoadPkcs12FromFile(CertificatePath, Settings.CertificatePassword);

                }

                // As it is kept: nothing is asked of the certificate authority
                // before the server listens.
                if (Settings.UseAcme)
                    Acme = new AcmeCertificates(Settings, Logger, Settings.AcmePollInterval, Settings.AcmeRetryInterval);

            }

            #endregion

        }

        #endregion


        #region (private) RestrictToOwner()

        /// <summary>
        /// The configuration - password hashes, one-time password secrets, the
        /// secrets of the peers, the TLS key - and the private directories of
        /// the logins closed to every other user of this machine: earlier
        /// versions left them readable under the usual umask. The data directory
        /// itself stays as it is, since what is mounted from there may be meant
        /// for others.
        /// </summary>
        private void RestrictToOwner()
        {

            var changed   = 0;
            var problems  = new List<String>();

            foreach (var directory in new[] {
                                          Settings.ConfigDirectory,
                                          Settings.ReplicationDirectory,
                                          Settings.TotpDirectory,
                                          Settings.PasskeysDirectory,
                                          Settings.AcmeDirectory,
                                          Path.GetDirectoryName(Settings.SSHHostKeyPath)!,
                                          Settings.SSHKeysDirectory,
                                          Path.Combine(Settings.DataDirectory, "homes")
                                      })
            {
                changed += PrivateFiles.Restrict(directory, out var refused);
                problems.AddRange(refused);
            }

            if (changed > 0)
                Logger.Log(LogLevel.Warning, $"{changed} file(s) and folder(s) of {Settings.ConfigDirectory} and of the private directories could be read by other users of this machine; now only by the user this server runs as. " +
                                              "Where others use this machine, take what was in there for known: change the passwords, one-time password secrets and secrets of the peers.");

            foreach (var problem in problems)
                Logger.Log(LogLevel.Warning, $"Other users of this machine may read this, and it cannot be changed: {problem}");

        }

        #endregion


        #region Start()

        /// <summary>
        /// The server, listening.
        /// </summary>
        public async Task Start()
        {

            Server = await MimirServer.Start(new MimirServerOptions {
                                                 FileSystem         = FileSystem,
                                                 ListenAddress      = ListenAddress(Settings.WebListenAddress)
                                                                          ?? throw new ArgumentException($"'{Settings.WebListenAddress}' is no address to listen on."),
                                                 Port               = Settings.WebPort,
                                                 Certificate        = FileCertificate,
                                                 CertificateChain   = Acme is AcmeCertificates acme ? () => acme.Current : null,
                                                 TLSALPN01Responder = Acme?.Responder,
                                                 FrontendDirectory  = Settings.FrontendDirectory,
                                                 ServerName         = Settings.ServerName,
                                                 Logger             = Logger,
                                                 Shares             = Shares,
                                                 Replication        = Replication,
                                                 PasskeyDomain      = Settings.PasskeyDomain,
                                                 Administration     = Settings.WebAdministration
                                                                          ? new Administration {
                                                                                Group        = Configuration.AdminGroup,
                                                                                WhyNotMount  = WhyNotMountFromTheBrowser,
                                                                                Url          = () => URL,
                                                                                Certificate  = () => CertificateSelfSigned ? CertificateFingerprint : null
                                                                            }
                                                                          : null
                                             });

            StartedAt = DateTimeOffset.UtcNow;

            // The port answers the certificate authority's handshakes now.
            Acme?.Start();

            Replication.Start();

            #region The command line over SSH

            if (Settings.SSHEnabled)
            {

                foreach (var (login, file) in Settings.AuthorizeSSHKeys)
                {

                    if (Accounts.Find(login) is null)
                        throw new InvalidOperationException($"--authorize-ssh-key: there is no login '{login}'.");

                    if (!File.Exists(file))
                        throw new InvalidOperationException($"--authorize-ssh-key: there is no file '{file}'.");

                    if (!SSHKeys.TryAuthorize(login, await File.ReadAllTextAsync(file), out var added, out var refused))
                        throw new InvalidOperationException($"--authorize-ssh-key: '{file}' - {refused}");

                    foreach (var fingerprint in added)
                        Logger.Log(LogLevel.Info, $"'{login}' may sign in over SSH with the key {fingerprint} now.");

                }

                SSH = await MimirSshServer.Start(new MimirSshServerOptions {
                                                     FileSystem     = FileSystem,
                                                     Keys           = SSHKeys,
                                                     Totp           = Totp,
                                                     Replication    = Replication,
                                                     // One brake for guesses over HTTP and over SSH.
                                                     Throttle       = Server.Throttle,
                                                     HostKey        = await LoadOrCreateHostKey(),
                                                     ListenAddress  = SSHListenAddress(Settings.SSHListenAddress)
                                                                          ?? throw new ArgumentException($"'{Settings.SSHListenAddress}' is no address to listen on."),
                                                     Port           = Settings.SSHPort,
                                                     ShellGroup     = Configuration.AdminGroup,
                                                     ShellHandler   = (session, context, token) => CommandLineOverSSH.Serve(this, session, context, token),
                                                     Logger         = Logger
                                                 });

            }

            #endregion

            #region Ready - for systemd, with Type=notify

            // The ports are bound: what comes after this service, and
            // "systemctl start", may go on now.
            Service.Notify("READY=1", $"STATUS=Serving {URL}");

            #endregion

        }

        #endregion

        #region (private) LoadOrCreateHostKey()

        /// <summary>
        /// The SSH host key in the configuration folder, made now where there
        /// is none yet. One that is there and cannot be read stops the start: a
        /// server with a new key is, to every client that knew the old one,
        /// another machine.
        /// </summary>
        private async Task<ISshHostKey> LoadOrCreateHostKey()
        {

            var path = Settings.SSHHostKeyPath;

            if (File.Exists(path))
            {
                try
                {
                    return SshKeyGenerator.LoadPrivateKey(await File.ReadAllTextAsync(path)).Key;
                }
                catch (Exception problem)
                {
                    throw new InvalidOperationException(
                              $"The SSH host key in '{path}' could not be read: {problem.Message} " +
                               "Repair it, or remove it for a new one - which every client that knows this server will take for another machine.",
                              problem
                          );
                }
            }

            PrivateFiles.CreateDirectory(Path.GetDirectoryName(path)!);

            var key = SshHostKey.GenerateEd25519();

            await SshKeyGenerator.WriteKeyPairAsync(key, path, Comment: $"mimir@{Settings.Hostname}");

            generated.Add($"an SSH host key, {key.AlgorithmNames[0]} {SshFingerprint.Sha256(key.PublicKeyBlob)}, in {path}");

            return key;

        }

        #endregion

        #region DisposeAsync()

        /// <summary>
        /// The server stopped.
        /// </summary>
        public async ValueTask DisposeAsync()
        {

            // systemd waits for the stop, rather than taking this for a crash.
            Service.Notify("STOPPING=1");

            // The sessions over SSH first, while the server they speak about is still there.
            if (SSH is not null)
                await SSH.DisposeAsync();

            await Replication.DisposeAsync();

            if (Server is not null)
                await Server.DisposeAsync();

            Replication.Log.Dispose();

            if (Acme is not null)
                await Acme.DisposeAsync();

            FileCertificate?.Dispose();

        }

        #endregion


        #region WhyNotMountFromTheBrowser(Directory)

        /// <summary>
        /// Why the directory - a full path - is not for the browser to mount;
        /// null where it is: below the data directory, and neither the private
        /// directories nor the configuration, which holds the secrets.
        /// Everything else of this machine is mounted on the command line,
        /// where a browser somebody got hold of does not reach.
        /// </summary>
        public String? WhyNotMountFromTheBrowser(String Directory)
        {

            var data      = Path.GetFullPath(Settings.DataDirectory);
            var relative  = Path.GetRelativePath(data, Directory);

            if (relative == "." || Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar)[0] == ".." || relative.Contains(':'))
                return $"In the browser only directories below {data} are mounted. For others: 'mount add <path> <directory>' on the server's command line.";

            if (relative.Split(Path.DirectorySeparatorChar)[0].Equals("homes", StringComparison.OrdinalIgnoreCase))
                return "Those are the private directories of the logins. 'mount add' on the server's command line mounts them, where that is what is wanted.";

            var config    = Path.GetFullPath(Settings.ConfigDirectory);

            foreach (var (outer, inner) in new[] { (config, Directory), (Directory, config) })
                if (Path.GetRelativePath(outer, inner) is String below && !Path.IsPathRooted(below) && below.Split(Path.DirectorySeparatorChar)[0] != "..")
                    return "The configuration of this server is there, with its secrets.";

            return null;

        }

        #endregion

        #region CertificateFingerprint

        /// <summary>
        /// The SHA-256 of the TLS certificate shown now, in hex - what a peer
        /// pins where the certificate is self-signed; null without TLS.
        /// </summary>
        public String? CertificateFingerprint

            => Certificate is not null
                   ? Convert.ToHexStringLower(SHA256.HashData(Certificate.RawData))
                   : null;

        #endregion


        #region (static) BuiltFrom()

        /// <summary>
        /// What this was built from: each repository's assembly with the commit
        /// its build stamped into it - see Directory.Build.props.
        /// </summary>
        public static IEnumerable<String> BuiltFrom()
        {

            foreach (var assembly in new[] { typeof(Program).Assembly,
                                             typeof(MimirServer).Assembly,
                                             typeof(Hermod.HTTP.HTTPServer).Assembly,
                                             typeof(org.GraphDefined.Vanaheimr.CLI.ICLI).Assembly })
            {

                var metadata    = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToArray();
                var repository  = metadata.FirstOrDefault(entry => entry.Key == "GitRepository")?.Value ?? assembly.GetName().Name;
                var commit      = metadata.FirstOrDefault(entry => entry.Key == "GitCommit")?.    Value ?? "unknown";

                yield return $"{repository,-15}{commit}";

            }

        }

        #endregion

        #region (static) ListenAddress(Text)

        /// <summary>
        /// The address a listen setting means: "any" for every IPv4 and IPv6
        /// address, "localhost" for this machine, or the one address it names.
        /// Null for what is none of those.
        /// </summary>
        public static Hermod.IPAddress? ListenAddress(String Text)
        {

            if (Text.Equals("any", StringComparison.OrdinalIgnoreCase))
                return IPvXAddress.Any;

            if (Text.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return IPvXAddress.Localhost;

            var text = Text.StartsWith('[') && Text.EndsWith(']')
                           ? Text[1..^1]
                           : Text;

            // IPAddress.TryParse speaks the old inet_aton: "1" is 0.0.0.1 and
            // "10.0.0" is 10.0.0.0. An address here is written out - four
            // numbers with dots, or IPv6 with its colons.
            return (text.Count(c => c == '.') == 3 || text.Contains(':')) &&
                   System.Net.IPAddress.TryParse(text, out var address)
                       ? Hermod.IPAddress.FromDotNet(address)
                       : null;

        }

        #endregion

        #region (static) IsLoopbackOnly(Text)

        /// <summary>
        /// Whether a listen setting lets in this machine alone: "localhost",
        /// or a loopback address such as 127.0.0.1 or ::1.
        /// </summary>
        public static Boolean IsLoopbackOnly(String Text)
        {

            if (Text.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return true;

            var text = Text.StartsWith('[') && Text.EndsWith(']')
                           ? Text[1..^1]
                           : Text;

            return ListenAddress(Text) is not null &&
                   System.Net.IPAddress.TryParse(text, out var address) &&
                   System.Net.IPAddress.IsLoopback(address);

        }

        #endregion

        #region (static) SSHHost(Settings)

        /// <summary>
        /// Where ssh and sftp are pointed, as the banner shows them: the
        /// hostname when SSH listens on every address - the command for
        /// another machine - 127.0.0.1 for "localhost" and for a server that
        /// has no hostname of its own, or the one address SSH listens on.
        /// </summary>
        public static String SSHHost(ServerSettings Settings)
        {

            var listen = Settings.SSHListenAddress;

            if (listen.Equals("any", StringComparison.OrdinalIgnoreCase))
                return Settings.Hostname.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                           ? "127.0.0.1"
                           : Settings.Hostname;

            if (listen.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return "127.0.0.1";

            return listen;

        }

        #endregion

        #region (static) SSHListenAddress(Text)

        /// <summary>
        /// The address an SSH listen setting means: as for HTTP, but
        /// "localhost" is 127.0.0.1 - where ssh and PuTTY go for it.
        /// </summary>
        public static Hermod.IPAddress? SSHListenAddress(String Text)

            => Text.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                   ? IPv4Address.Localhost
                   : ListenAddress(Text);

        #endregion

        #region (static) MakeUpPassword()

        /// <summary>
        /// A password nobody has seen before: 20 characters, about 116 bits.
        /// </summary>
        public static String MakeUpPassword()

            => new (RandomNumberGenerator.GetItems<Char>(passwordCharacters, 20));

        #endregion

        #region (private static) CreateSelfSigned(Hostname)

        /// <summary>
        /// A self-signed server certificate for the hostname and the loopback
        /// addresses, valid for two years. Browsers warn about it; it is there
        /// so that passwords never cross the network in the clear, until a real
        /// certificate takes its place.
        /// </summary>
        private static X509Certificate2 CreateSelfSigned(String Hostname)
        {

            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

            var request = new CertificateRequest($"CN={Hostname}, O=Vanaheimr Mimir (self-signed)", key, HashAlgorithmName.SHA256);

            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([ new Oid("1.3.6.1.5.5.7.3.1") ], false));   // serverAuth

            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(Hostname);
            if (Hostname != "localhost")
                names.AddDnsName("localhost");
            names.AddIpAddress(System.Net.IPAddress.Loopback);
            names.AddIpAddress(System.Net.IPAddress.IPv6Loopback);
            request.CertificateExtensions.Add(names.Build());

            var now = DateTimeOffset.UtcNow;

            return request.CreateSelfSigned(now.AddDays(-1), now.AddYears(2));

        }

        #endregion

    }

}
