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

#region Usings

using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.Hermod;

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
    /// <see cref="Start"/> binds the port.
    /// </remarks>
    public sealed class MimirInstance : IAsyncDisposable
    {

        #region Data

        /// <summary>
        /// The characters a made-up password is made of: none that look like
        /// another in a terminal's font, so that it can be typed off the screen.
        /// </summary>
        private const String passwordCharacters = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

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

        /// <summary>The TLS certificate; null without TLS.</summary>
        public X509Certificate2?      Certificate               { get; }

        /// <summary>The file the certificate was read from.</summary>
        public String?                CertificatePath           { get; }

        /// <summary>Whether the certificate is one this server made out to itself.</summary>
        public Boolean                CertificateSelfSigned     { get; }

        /// <summary>
        /// What this start made because it was not there: the certificate, the
        /// first login, the first mount.
        /// </summary>
        public IReadOnlyList<String>  Generated                 { get; }

        /// <summary>
        /// The password of the login the first start made, to be shown once;
        /// null where no login was made.
        /// </summary>
        public String?                FirstAccountPassword      { get; }

        /// <summary>The server, once it is started.</summary>
        public MimirServer?           Server                    { get; private set; }

        /// <summary>When it was started.</summary>
        public DateTimeOffset         StartedAt                 { get; private set; }

        /// <summary>Where the frontend is in a browser.</summary>
        public String                 URL
            => $"{(Certificate is not null ? "https" : "http")}://{Settings.Hostname}:{Server?.Port ?? Settings.Port}/";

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

            var generated  = new List<String>();

            Directory.CreateDirectory(Settings.ConfigDirectory);
            Directory.CreateDirectory(Settings.DataDirectory);

            #region The logins: one made up, where there are none

            Accounts = new Accounts(Settings.UsersFilePath);

            if (Accounts.Count == 0)
            {

                FirstAccountPassword = MakeUpPassword();

                Accounts.Add(Configuration.FirstAccountName, FirstAccountPassword, [ Configuration.AdminGroup ]);

                generated.Add($"the login '{Configuration.FirstAccountName}' (group @{Configuration.AdminGroup}) in {Settings.UsersFilePath}");

            }

            #endregion

            #region The mounts: one to share, where there is no file

            Mounts      = new MountTable(Settings.MountsFilePath);
            FileSystem  = new VirtualFileSystem(Settings.DataDirectory, Accounts, Mounts);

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

            #region The certificate: the one given, or one made up

            if (Settings.UseTLS)
            {

                if (Settings.CertificatePath is String given)
                {
                    CertificatePath  = Path.GetFullPath(given);
                    Certificate      = X509CertificateLoader.LoadPkcs12FromFile(CertificatePath, Settings.CertificatePassword);
                }

                else
                {

                    CertificatePath = Settings.GeneratedCertificatePath;

                    if (!File.Exists(CertificatePath))
                    {

                        using var created = CreateSelfSigned(Settings.Hostname);

                        File.WriteAllBytes(CertificatePath, created.Export(X509ContentType.Pfx, Settings.CertificatePassword));

                        generated.Add($"a self-signed TLS certificate for {Settings.Hostname} in {CertificatePath}");

                    }

                    Certificate = X509CertificateLoader.LoadPkcs12FromFile(CertificatePath, Settings.CertificatePassword);

                }

                CertificateSelfSigned = Certificate.SubjectName.RawData.AsSpan().SequenceEqual(Certificate.IssuerName.RawData);

            }

            #endregion

            Generated = generated;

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
                                                 ListenAddress      = ListenAddress(Settings.ListenAddress)
                                                                          ?? throw new ArgumentException($"'{Settings.ListenAddress}' is no address to listen on."),
                                                 Port               = Settings.Port,
                                                 Certificate        = Certificate,
                                                 FrontendDirectory  = Settings.FrontendDirectory,
                                                 ServerName         = Settings.ServerName,
                                                 Logger             = Logger
                                             });

            StartedAt = DateTimeOffset.UtcNow;

        }

        #endregion

        #region DisposeAsync()

        /// <summary>
        /// The server stopped.
        /// </summary>
        public async ValueTask DisposeAsync()
        {

            if (Server is not null)
                await Server.DisposeAsync();

            Certificate?.Dispose();

        }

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
