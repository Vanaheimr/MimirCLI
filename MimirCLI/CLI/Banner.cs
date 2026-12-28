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

using System.Security.Cryptography.X509Certificates;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// What somebody who just started the server needs to know: where it
    /// answers, what it was built from, where its files are, who may sign in
    /// and what is shared with whom - and, in a box, what has to be done
    /// before it is let near the Internet.
    /// </summary>
    /// <remarks>
    /// The same lines 'config' prints at the prompt, so that what scrolled away
    /// can be had back without a restart.
    /// </remarks>
    public static class Banner
    {

        #region Data

        /// <summary>
        /// Where the values begin.
        /// </summary>
        public const Int32 Column = 19;

        #endregion


        #region Lines(Server, AtStart = true)

        /// <summary>
        /// The banner, line by line, beginning and ending with an empty one.
        /// </summary>
        /// <param name="Server">The started server.</param>
        /// <param name="AtStart">Whether this is the banner at the start, which alone says what the first start generated - the password of its login among it, which is shown once.</param>
        public static IReadOnlyList<String> Lines(MimirInstance  Server,
                                                  Boolean        AtStart   = true)
        {

            var settings  = Server.Settings;
            var lines     = new List<String> { "" };

            void Add(String Label, String Value)
            {

                var said = Value.Split('\n');

                lines.Add($"  {Label}".PadRight(Column) + said[0]);

                foreach (var more in said.Skip(1))
                    lines.Add(new String(' ', Column) + more);

            }

            Add("web",             $"{Server.URL} - " +
                                   (MimirInstance.IsLoopbackOnly(settings.WebListenAddress)
                                        ? $"listening on {settings.WebListenAddress} only,\n" +
                                          $"port {Server.Server?.Port ?? settings.WebPort} - '--web-listen any' lets other machines in"
                                        : $"listening on {settings.WebListenAddress}, port {Server.Server?.Port ?? settings.WebPort}"));
            Add("WebDAV",          $"{Server.URL}dav/\n" +
                                    "the files as a network drive, signed in with a login");
            if (Server.SSH is MimirSshServer ssh)
            {

                var keyed   = Server.SSHKeys.LoginsWithKeys().
                                             Where (login => Server.Accounts.Find(login) is not null).
                                             ToArray();

                var admins  = keyed.Where(login => Server.Accounts.Find(login)?.IsIn(Configuration.AdminGroup) == true).
                                    ToArray();

                Add("SSH",         $"{Server.SSHCommand} - the command line\n" +
                                   $"listening on {settings.SSHListenAddress}, host key\n" +
                                   $"{ssh.HostKey}\n" +
                                   (admins.Length == 0
                                        ? $"no login of @{Configuration.AdminGroup} has a key yet:\n'user keys <login> add <public key>'"
                                        : $"with a key: {String.Join(", ", admins)}"));

                Add("SFTP",        $"{Server.SFTPCommand} - the files\n" +
                                   (keyed.Length == 0
                                        ? "for every login with a key - none has one yet"
                                        : $"for every login with a key: {String.Join(", ", keyed)}"));

            }
            else
                Add("SSH",         "off (--no-ssh)");

            Add("frontend",        settings.FrontendDirectory is String frontend
                                       ? $"{frontend} (--frontend)"
                                       : "built in - libs/Mimir/Frontend, as it was when this was built");
            Add("built from",      String.Join("\n", MimirInstance.BuiltFrom()));

            Add("configuration",   settings.ConfigDirectory);
            Add("data",            $"{settings.DataDirectory} - the private directories in {Server.FileSystem.HomesDirectory}");
            Add("trash",           settings.KeepVersionsDays > 0
                                       ? $"what is removed or replaced is kept for {settings.KeepVersionsDays:0.#} day(s)"
                                       : "off (--keep-versions 0): what is removed or replaced is gone");
            Add("logins",          Server.Accounts.Count == 1
                                       ? $"1 in {settings.UsersFilePath}"
                                       : $"{Server.Accounts.Count} in {settings.UsersFilePath}");

            Add("mounts",          Server.Mounts.All.Count == 0
                                       ? "none - 'mount add <path> <directory>' shares a directory"
                                       : String.Join("\n", Server.Mounts.All.Select(mount => Describe(Server, mount))));

            Add("TLS certificate", Server.Certificate is { } certificate
                                       ? $"{certificate.GetNameInfo(X509NameType.SimpleName, false)}" +
                                         $"{(Server.CertificateSelfSigned ? ", self-signed" : Server.Acme?.Current is not null ? $", from {Server.Acme.Authority}" : "")}, " +
                                         $"valid until {certificate.NotAfter:yyyy-MM-dd}" +
                                         // What a sync client and a peer pin, where nobody vouches for it.
                                         (Server.CertificateSelfSigned && Server.CertificateFingerprint is String sha256
                                              ? $"\nSHA-256 {sha256}"
                                              : "") +
                                         (Server.Acme is { Current: null } acme
                                              ? $"\nmeanwhile - the one from {acme.Authority} is being fetched (--acme)"
                                              : "")
                                       : "none - plain HTTP (--no-tls)");

            Add("replication",     Server.Replication.Peers.All.Count == 0
                                       ? $"node {Server.Replication.NodeId}, with nobody yet -\n'peer add <name> <url>' adds another server"
                                       : $"node {Server.Replication.NodeId}, with\n" + String.Join("\n", Server.Replication.Peers.All.Select(peer => $"{peer.Name} at {peer.Url}")));

            Add("console log",     $"from {CLILogger.Name(Server.Logger.MinimumLevel)} up - 'log' changes it");

            lines.AddRange(Box(Server, AtStart));

            lines.Add("");

            return lines;

        }

        #endregion

        #region Describe(Server, Mount)

        /// <summary>
        /// A mount in one line: where it is shown, where its files are, who
        /// may do what - and whether its directory is there at all.
        /// </summary>
        public static String Describe(MimirInstance  Server,
                                      Mount          Mount)
        {

            var directory  = Server.FileSystem.ResolveDirectory(Mount.Directory);
            var grants     = Mount.Grants.Count > 0
                                 ? String.Join(", ", Mount.Grants.Select(grant => grant.ToString()))
                                 : "nobody";

            return $"{Mount.Path} -> {directory} ({grants})" +
                   (Directory.Exists(directory) ? "" : "  <- NOT THERE");

        }

        #endregion

        #region (private static) Box(Server, AtStart)

        /// <summary>
        /// What has to be done before the server is let near the Internet, in a
        /// box; nothing where there is nothing to do.
        /// </summary>
        private static IEnumerable<String> Box(MimirInstance  Server,
                                               Boolean        AtStart)
        {

            var said      = new List<String>();
            var settings  = Server.Settings;

            // SSH never takes a password - what a made-up one is for, and what is.
            String[] passwordIsForTheWeb = [ "  The password is for the web. SSH takes a key, never a password:",
                                             $"    user keys {Configuration.FirstAccountName} add <public key>" ];

            if (AtStart && Server.Generated.Count > 0)
            {
                said.Add("First start - generated:");
                said.AddRange(Server.Generated.Select(what => $"  {what}"));
            }

            if (AtStart && Server.FirstStartFile is String file)
            {
                // Under systemd: the banner goes into the journal, the password does not.
                said.Add($"There was no login, so one was made up for you: login '{Configuration.FirstAccountName}'.");
                said.Add($"  Its password is not in the journal. Read it once, then delete the file:");
                said.Add($"    sudo cat {file}");
                said.Add($"  'user passwd {Configuration.FirstAccountName}' changes it, 'user add <name>' adds another.");
                said.AddRange(passwordIsForTheWeb);
            }

            else if (AtStart && Server.FirstStartFileProblem is String problem)
            {
                said.Add($"There was no login, so one was made up: login '{Configuration.FirstAccountName}'. Its password could");
                said.Add($"  not be written to {problem}");
                said.Add($"  It is not in the journal either. 'user passwd {Configuration.FirstAccountName}' over SSH gives it one you know.");
            }

            else if (AtStart && Server.FirstAccountPassword is String password)
            {
                said.Add($"There was no login, so one was made up for you, shown this once:");
                said.Add($"  login '{Configuration.FirstAccountName}', password '{password}'");
                said.Add($"  'user passwd {Configuration.FirstAccountName}' changes it, 'user add <name>' adds another.");
                said.AddRange(passwordIsForTheWeb);
            }

            foreach (var mount in Server.Mounts.All)
            {

                var directory = Server.FileSystem.ResolveDirectory(mount.Directory);

                if (!Directory.Exists(directory))
                    said.Add($"The mount {mount.Path} has no directory: {directory} is not there. Logins see it, " +
                              "and are told it is unavailable - a disk to mount?");

            }

            if (Server.Certificate is null && !MimirInstance.IsLoopbackOnly(settings.WebListenAddress))
                said.Add("Plain HTTP to other machines: passwords cross the network in the clear. Only behind a reverse " +
                         "proxy that speaks TLS for this server, or '--web-listen localhost'.");

            if (Server.Acme is AcmeCertificates acmeCertificates)
            {

                // --acme with the web port on the loopback only is turned away
                // before a start: the certificate authority could not reach it.
                if (Server.Server?.Port is UInt16 port && port != 443)
                    said.Add($"{acmeCertificates.Authority} proves {settings.Hostname} on its port 443, and this server listens on " +
                             $"{port}: a port-forward from 443 to {port} is needed, or --web-port 443.");

            }

            else if (Server.CertificateSelfSigned && settings.Hostname != "localhost")
                said.Add($"The TLS certificate is self-signed: replace {Server.CertificatePath} with a real one " +
                         $"for {settings.Hostname}, give --certificate <file.pfx>, or --acme <e-mail> for one from Let's Encrypt.");

            if (Server.Certificate is { } certificate && !certificate.MatchesHostname(settings.Hostname))
                said.Add($"The TLS certificate is not for '{settings.Hostname}': " +
                         $"{certificate.GetNameInfo(X509NameType.SimpleName, false)}.");

            if (said.Count == 0)
                yield break;

            yield return "";
            yield return "  ┌─ Read this " + new String('─', 65);

            // A line that begins indented is part of the one before it, and
            // stays as far in when it is broken.
            foreach (var line in said)
            {

                var indent = new String(' ', line.Length - line.TrimStart(' ').Length);

                foreach (var wrapped in Usage.Wrap(line, $"  │ {indent}", $"  │   {indent}"))
                    yield return wrapped;

            }

            yield return "  └" + new String('─', 77);

        }

        #endregion

    }

}
