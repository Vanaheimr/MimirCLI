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

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// What one start of the server runs with: the defaults of
    /// <see cref="Configuration"/>, and whatever the switches said instead.
    /// </summary>
    /// <remarks>
    /// Only what somebody plausibly wants to change for one run has a switch:
    /// who the server is, where it listens, where its files are and how much
    /// it says. Nothing a switch says is written anywhere.
    /// </remarks>
    public sealed class ServerSettings
    {

        #region Identity & port

        /// <summary>The public hostname: in the URL the banner shows, and in the self-signed certificate.</summary>
        public String     Hostname              { get; set; } = Configuration.Hostname;

        /// <summary>The name the server gives itself.</summary>
        public String     ServerName            { get; set; } = Configuration.ServerName;

        /// <summary>The web port, HTTP(S); 0 for one the operating system picks - in the tests.</summary>
        public UInt16     WebPort               { get; set; } = Configuration.WebPort;

        /// <summary>
        /// The domain new passkeys are for; null for the host name the browser is at. Servers that
        /// replicate need one they are all below, for a passkey to work at each of them.
        /// </summary>
        public String?    PasskeyDomain         { get; set; }

        /// <summary>Whether the logins of the admin group administer the server in the browser as well.</summary>
        public Boolean    WebAdministration     { get; set; } = Configuration.WebAdministration;

        /// <summary>"any", "localhost" or one IP address.</summary>
        public String     WebListenAddress      { get; set; } = Configuration.WebListenAddress;

        #endregion

        #region The command line over SSH

        /// <summary>Whether the command line is served over SSH.</summary>
        public Boolean    SSHEnabled            { get; set; } = Configuration.EnableSSH;

        /// <summary>The SSH port; 0 for one the operating system picks - in the tests.</summary>
        public UInt16     SSHPort               { get; set; } = Configuration.SSHPort;

        /// <summary>"any", "localhost" or one IP address.</summary>
        public String     SSHListenAddress      { get; set; } = Configuration.SSHListenAddress;

        /// <summary>Keys to let logins in with, from --authorize-ssh-key: the login and the file of the key.</summary>
        public List<(String Login, String File)>  AuthorizeSSHKeys  { get; } = [];

        #endregion

        #region TLS

        /// <summary>Whether the server speaks TLS.</summary>
        public Boolean    UseTLS                { get; set; } = Configuration.UseTLS;

        /// <summary>
        /// A PKCS#12 file with the server's certificate and key. Null: the
        /// self-signed one generated into the configuration folder.
        /// </summary>
        public String?    CertificatePath       { get; set; }

        /// <summary>The password of the certificate file.</summary>
        public String     CertificatePassword   { get; set; } = Configuration.CertificatePassword;

        /// <summary>
        /// The e-mail address of the account at the ACME certificate authority,
        /// from --acme: with it, the certificate for the hostname comes from
        /// there and is renewed while the server runs. Null: none.
        /// </summary>
        public String?    AcmeContact           { get; set; }

        /// <summary>
        /// The directory of the ACME certificate authority: Let's Encrypt, its
        /// staging with --acme-staging, or the one of --acme-directory.
        /// </summary>
        public Uri        AcmeDirectoryURL      { get; set; } = Hermod.ACME.ACMEClient.LetsEncrypt;

        /// <summary>How often an order at the certificate authority is looked at; null for every two seconds. No switch sets it: it is for the tests.</summary>
        public TimeSpan?  AcmePollInterval      { get; set; }

        /// <summary>How long to wait after the certificate authority failed; null for an hour. No switch sets it: it is for the tests.</summary>
        public TimeSpan?  AcmeRetryInterval     { get; set; }

        /// <summary>Whether the certificate comes from an ACME certificate authority.</summary>
        public Boolean    UseAcme
            => AcmeContact is not null;

        #endregion

        #region Folders

        /// <summary>The logins, the mounts and the TLS certificate.</summary>
        public String     ConfigDirectory       { get; set; } = DefaultFolder("config");

        /// <summary>The private directories of the logins, and what relative mount directories are relative to.</summary>
        public String     DataDirectory         { get; set; } = DefaultFolder("data");

        /// <summary>For how many days what is removed or replaced is kept; 0 for not at all.</summary>
        public Double     KeepVersionsDays      { get; set; } = Configuration.KeepVersionsDays;

        /// <summary>For how many days it is remembered which files and directories were removed; null for ever.</summary>
        public Double?    KeepRemovalsDays      { get; set; } = Configuration.KeepRemovalsDays;

        /// <summary>
        /// The web frontend from this directory - the webpack output, while
        /// working on it - instead of the one built into the server.
        /// </summary>
        public String?    FrontendDirectory     { get; set; }

        /// <summary>The logins.</summary>
        public String     UsersFilePath
            => Path.Combine(ConfigDirectory, "users.json");

        /// <summary>The mounts.</summary>
        public String     MountsFilePath
            => Path.Combine(ConfigDirectory, "mounts.json");

        /// <summary>The links for people without a login - as hashes of their tokens.</summary>
        public String     SharesFilePath
            => Path.Combine(ConfigDirectory, "shares.json");

        /// <summary>The self-signed certificate of the first start.</summary>
        public String     GeneratedCertificatePath
            => Path.Combine(ConfigDirectory, "server.pfx");

        /// <summary>
        /// The account key at the ACME certificate authority, and the
        /// certificate from it: account.pem, fullchain.pem and privkey.pem.
        /// </summary>
        public String     AcmeDirectory
            => Path.Combine(ConfigDirectory, "acme");

        /// <summary>The SSH host key, made at the first start that serves SSH.</summary>
        public String     SSHHostKeyPath
            => Path.Combine(ConfigDirectory, "ssh", "ssh_host_ed25519_key");

        /// <summary>The logins' SSH keys: one authorized_keys file per login.</summary>
        public String     SSHKeysDirectory
            => Path.Combine(ConfigDirectory, "ssh", "authorized");

        /// <summary>The logins' one-time password secrets: one JSON file per login.</summary>
        public String     TotpDirectory
            => Path.Combine(ConfigDirectory, "totp");

        /// <summary>The logins' passkeys: one JSON file per login.</summary>
        public String     PasskeysDirectory
            => Path.Combine(ConfigDirectory, "passkeys");

        /// <summary>The other servers this one replicates with, and the secrets it shares with them.</summary>
        public String     PeersFilePath
            => Path.Combine(ConfigDirectory, "peers.json");

        /// <summary>This server's id and the journal of everything it replicates.</summary>
        public String     ReplicationDirectory
            => Path.Combine(ConfigDirectory, "replication");

        #endregion

        #region Console

        /// <summary>From which level up the log is written to the console; null for none of it.</summary>
        public LogLevel?  ConsoleLogLevel       { get; set; } = LogLevel.Info;

        #endregion

        #region systemd

        /// <summary>
        /// The service systemd started this as, or none; null for what the
        /// environment says - in the tests, a service of their own.
        /// </summary>
        public Systemd.SystemdService?  Service  { get; set; }

        #endregion


        #region (static) DefaultFolder(Name)

        /// <summary>
        /// Where a folder is when no switch says: beside the project in a
        /// checkout of this repository, wherever the server is started from;
        /// and in the current directory anywhere else, which is the folder a
        /// published server is started in.
        /// </summary>
        /// <remarks>
        /// A checkout is recognised by the solution file at its root, looked
        /// for upwards from the binary and from the current directory. "dotnet
        /// run --project MimirCLI" from the repository root and F5 in an IDE
        /// then use the same config/ rather than one each.
        /// </remarks>
        /// <param name="Name">The folder's name.</param>
        public static String DefaultFolder(String Name)
        {

            foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            {

                var directory = new DirectoryInfo(start);

                while (directory is not null)
                {

                    if (File.Exists(Path.Combine(directory.FullName, "MimirCLI.slnx")))
                        return Path.Combine(directory.FullName, "MimirCLI", Name);

                    directory = directory.Parent;

                }

            }

            return Path.Combine(Environment.CurrentDirectory, Name);

        }

        #endregion

    }

}
