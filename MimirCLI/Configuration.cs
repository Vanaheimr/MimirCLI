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
    /// The defaults of this file server.
    ///
    /// Everything the server needs lives here in the repository - there are NO environment variables
    /// to set on the host (systemd's own, which say that it started the server, aside). To change a default for good, edit the values below and rebuild; to change
    /// one for a single start, the switches (-h lists them) override the most common ones without
    /// writing them anywhere. What changes while the server runs - logins and mounts - is kept in
    /// the config/ folder and changed at the server's prompt; see <see cref="ServerSettings.ConfigDirectory"/>.
    /// </summary>
    public static class Configuration
    {

        #region Identity & port

        /// <summary>
        /// The public hostname: in the URL the banner shows, and the name the self-signed certificate
        /// of the first start is made out to.
        /// </summary>
        public const String    Hostname                 = "localhost";

        /// <summary>
        /// The name the server gives itself - in the browser's title bar and in its HTTP headers.
        /// </summary>
        public const String    ServerName               = "Mimir";

        // 8443 so the server runs anywhere without root. For a real Internet-facing server change it
        // to 443 (needs CAP_NET_BIND_SERVICE on Linux, or a port-forward).
        /// <summary>The web port: the frontend, the HTTP API, WebDAV, sync clients and peers.</summary>
        public const UInt16    WebPort                  = 8443;

        /// <summary>
        /// The address the web port is bound on: "localhost" for this machine only - nothing is
        /// reached from elsewhere before a switch says so (--web-listen any), as with SSH - "any" for
        /// every IPv4 and IPv6 address, or one address.
        /// </summary>
        public const String    WebListenAddress         = "localhost";

        #endregion

        #region Transport security (TLS)

        /// <summary>
        /// Speak TLS. Off only behind a reverse proxy that speaks it for this server: logins send their
        /// passwords to it.
        /// </summary>
        public const Boolean   UseTLS                   = true;

        /// <summary>
        /// Password protecting the generated <c>config/server.pfx</c>. A self-signed certificate is
        /// generated on first run; replace it with a real certificate (e.g. Let's Encrypt) for the
        /// hostname before the server is reached from anywhere but here.
        /// </summary>
        public const String    CertificatePassword      = "mimir-server-certificate";

        #endregion

        #region The command line over SSH

        /// <summary>
        /// Serve the command line over SSH as well - the way to it for a server that runs as a
        /// service, without a console to type at. Keys only, and only for the logins of
        /// <see cref="AdminGroup"/>.
        /// </summary>
        public const Boolean   EnableSSH                = true;

        /// <summary>
        /// The SSH port. Not 22, which the machine's own sshd has; SFTP comes on this port as well,
        /// in a later step.
        /// </summary>
        public const UInt16    SSHPort                  = 8022;

        /// <summary>
        /// The address the SSH port is bound on: "localhost" - the command line is for the machine's
        /// own administrators, from elsewhere through an ssh tunnel - "any", or one address.
        /// </summary>
        public const String    SSHListenAddress         = "localhost";

        #endregion

        #region Administration in the browser

        /// <summary>
        /// Let the logins of <see cref="AdminGroup"/> administer the server in the browser: logins,
        /// mounts and their grants, and the other servers. Off, all of that is for the command line -
        /// on the console and over SSH - alone.
        /// </summary>
        public const Boolean   WebAdministration        = true;

        #endregion

        #region Trash and old versions

        /// <summary>
        /// For how many days what is removed or replaced is kept, to be brought back; 0 for not at
        /// all. The old versions of a file are thinned over that time, and a disk that runs full
        /// takes them earlier.
        /// </summary>
        public const Double    KeepVersionsDays         = 30;

        #endregion

        #region The replication

        /// <summary>
        /// For how many days this server remembers which files and directories were removed, and
        /// tells it to servers and sync clients that still have them; null for ever.
        /// </summary>
        public static readonly Double?  KeepRemovalsDays  = 365;

        /// <summary>
        /// The least it may be set to: a sync client that was away for longer - on holiday, say -
        /// does not learn what was removed meanwhile.
        /// </summary>
        public const Double    LeastKeepRemovalsDays    = 30;

        #endregion

        #region The first start

        /// <summary>
        /// The login made on the first start, when there is none - with a password made up then and
        /// shown once.
        /// </summary>
        public const String    FirstAccountName         = "admin";

        /// <summary>
        /// The group the first login is put into. Its logins get the command line over SSH; nothing in
        /// the virtual file system is special about it - it is simply the group a mount of everybody's
        /// private directories would be granted to.
        /// </summary>
        public const String    AdminGroup               = "admins";

        /// <summary>
        /// The mount made on the first start, when there is no mounts.json: a directory everybody may
        /// read and write, so that there is something to share right away.
        /// </summary>
        public const String    SharedMountPath          = "/shared";

        /// <summary>
        /// Where its files are - relative to the data directory.
        /// </summary>
        public const String    SharedMountDirectory     = "shared";

        #endregion

    }

}
