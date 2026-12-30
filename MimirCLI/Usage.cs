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
    /// What -h says, and the 80 columns everything the program says before
    /// its prompt is kept to.
    /// </summary>
    public static class Usage
    {

        #region Data

        /// <summary>
        /// How wide a line may be.
        /// </summary>
        public const Int32 Width       = 80;

        /// <summary>
        /// Where the explanation of a switch begins.
        /// </summary>
        public const Int32 TextColumn  = 26;

        private static readonly String[] synopsis = [
            "[--hostname <name>]", "[--name <server name>]",
            "[--web-port <number>]", "[--web-listen <address>]",
            "[--passkey-domain <domain>]", "[--no-web-admin]",
            "[--ssh-port <number>]", "[--ssh-listen <address>]", "[--no-ssh]",
            "[--authorize-ssh-key <login>=<file.pub>]",
            "[--certificate <file.pfx>]", "[--certificate-password <pw>]", "[--no-tls]",
            "[--acme <e-mail> [--acme-staging | --acme-directory <url>]]",
            "[--config <dir>]", "[--data <dir>]", "[--keep-versions <days>]",
            "[--keep-removals <days>|forever]", "[--frontend <dir>]",
            "[--verbose | --quiet | --log-level <level>]", "[--systemd-unit]", "[--version]"
        ];

        #endregion


        #region Lines()

        /// <summary>
        /// Everything -h prints, line by line.
        /// </summary>
        public static IEnumerable<String> Lines()
        {

            foreach (var line in WrapItems(synopsis, "Usage: MimirCLI ", new String(' ', 16)))
                yield return line;

            yield return "";
            yield return "A file server: the private directory of every login, and the directories";
            yield return "of the server it shares with them, in the browser. Every default is in";
            yield return "Configuration.cs; a switch changes one for this start only.";
            yield return "";

            yield return "Who it is:";
            foreach (var line in Switch("--hostname <name>",             $"the public hostname - in the URL the banner shows and in the self-signed " +
                                                                          $"certificate of the first start (default: {Configuration.Hostname})")) yield return line;
            foreach (var line in Switch("--name <server name>",          $"what the server calls itself in the browser (default: {Configuration.ServerName})")) yield return line;
            yield return "";

            yield return "Where it listens:";
            foreach (var line in Switch("--web-port <number>",           $"the web port: the browser, WebDAV, sync clients, peers (default: {Configuration.WebPort}; " +
                                                                          "on the Internet: 443; 0 for one the system picks, which the banner shows)")) yield return line;
            foreach (var line in Switch("--web-listen <address>",         "'localhost' for this machine only, 'any' for every IPv4 and IPv6 address, " +
                                                                         $"or one address (default: {Configuration.WebListenAddress})")) yield return line;
            yield return "";

            yield return "In the browser:";
            foreach (var line in Switch("--passkey-domain <domain>",      "what new passkeys are for: 'example.org' for servers that replicate as " +
                                                                          "files-a.example.org and files-b.example.org, so that a passkey works at " +
                                                                          "each of them (default: the host name the browser is at)")) yield return line;
            foreach (var line in Switch("--no-web-admin",                $"no administration there: @{Configuration.AdminGroup} manages logins, mounts and " +
                                                                          "the other servers on the command line only")) yield return line;
            yield return "";

            yield return "SSH - SFTP for every login with a key, the command line for @" + Configuration.AdminGroup + ":";
            foreach (var line in Switch("--ssh-port <number>",           $"the SSH port (default: {Configuration.SSHPort}; 0 for one the system picks)")) yield return line;
            foreach (var line in Switch("--ssh-listen <address>",         "'localhost' for this machine only, 'any' or one address " +
                                                                         $"(default: {Configuration.SSHListenAddress})")) yield return line;
            foreach (var line in Switch("--no-ssh",                       "neither SFTP nor the command line over SSH: the console alone")) yield return line;
            foreach (var line in Switch("--authorize-ssh-key <login>=<file.pub>",
                                                                          "let the login in with the public key in the file - kept in the configuration " +
                                                                          "folder from then on; may be given more than once")) yield return line;
            yield return "";

            yield return "TLS:";
            foreach (var line in Switch("--certificate <file.pfx>",       "the server's certificate and key as PKCS#12, instead of the self-signed " +
                                                                          "one generated into the configuration folder on the first start")) yield return line;
            foreach (var line in Switch("--certificate-password <pw>",    "the password of that file (default: Configuration.CertificatePassword)")) yield return line;
            foreach (var line in Switch("--no-tls",                       "plain HTTP - only behind a reverse proxy that speaks TLS for this server")) yield return line;
            foreach (var line in Switch("--acme <e-mail>",                "the certificate for --hostname from Let's Encrypt, renewed while the server " +
                                                                          "runs; the address is the account's contact, and its terms of service are " +
                                                                          "agreed to. The name is proven on port 443 of the hostname (tls-alpn-01): " +
                                                                          "--web-listen any, and --web-port 443 or a port-forward from 443. Until it is there, the self-signed " +
                                                                          "one is shown")) yield return line;
            foreach (var line in Switch("--acme-staging",                 "Let's Encrypt's staging instead, whose certificates nobody trusts - to try " +
                                                                          "it out without running into its rate limits")) yield return line;
            foreach (var line in Switch("--acme-directory <url>",         "another ACME certificate authority, by the URL of its directory")) yield return line;
            yield return "";

            yield return "Files:";
            foreach (var line in Switch("--config <dir>",                 "the logins (users.json), the mounts (mounts.json), the TLS certificate and the SSH keys " +
                                                                         $"(default: {Shorter(ServerSettings.DefaultFolder("config"))})")) yield return line;
            foreach (var line in Switch("--data <dir>",                   "the private directories of the logins, and what relative mount directories " +
                                                                         $"are relative to (default: {Shorter(ServerSettings.DefaultFolder("data"))})")) yield return line;
            foreach (var line in Switch("--keep-versions <days>",        $"how long what is removed or replaced can be brought back; 0 keeps nothing " +
                                                                         $"(default: {Configuration.KeepVersionsDays:0} days)")) yield return line;
            foreach (var line in Switch("--keep-removals <days>|forever", "how long other servers and sync clients are told which files were removed; one " +
                                                                          "that was away for longer keeps them " +
                                                                         $"(default: {Configuration.KeepRemovalsDays:0} days, at least {Configuration.LeastKeepRemovalsDays:0})")) yield return line;
            foreach (var line in Switch("--frontend <dir>",               "serve the web frontend from this directory - the webpack output of " +
                                                                          "'npm run watch' in libs/Mimir/Frontend - instead of the built-in one")) yield return line;
            yield return "";

            yield return "The console:";
            foreach (var line in Switch("--verbose",                      "show the log from debug up")) yield return line;
            foreach (var line in Switch("--quiet",                        "show warnings and errors only")) yield return line;
            foreach (var line in Switch("--log-level <level>",           $"one of {String.Join(", ", CLILogger.Levels)} (default: info); 'log' at the " +
                                                                          "prompt changes it while the server runs")) yield return line;
            foreach (var line in Switch("--systemd-unit",                 "write a systemd service unit for these switches, and start nothing - see " +
                                                                          "docs/systemd.md")) yield return line;
            foreach (var line in Switch("--version",                      "what this was built from, and nothing else")) yield return line;
            foreach (var line in Switch("-h, --help",                     "this")) yield return line;
            yield return "";

            yield return "Once it runs, 'help' at its prompt lists what it can be asked - logins,";
            yield return "mounts, who may see what - and Tab completes it.";

        }

        #endregion

        #region Switch(Name, Text)

        /// <summary>
        /// One switch with its explanation: beside it where there is room, and
        /// on the lines below where there is none.
        /// </summary>
        public static IEnumerable<String> Switch(String Name, String Text)
        {

            var indent = new String(' ', TextColumn);
            var first  = $"  {Name}";

            if (first.Length + 2 <= TextColumn)
                return Wrap(Text, first.PadRight(TextColumn), indent);

            return [ first, .. Wrap(Text, indent, indent) ];

        }

        #endregion

        #region Wrap(Text, First, Rest) / WrapItems(Items, First, Rest)

        /// <summary>
        /// A text broken between its words into lines of at most <see cref="Width"/>
        /// columns, the first beginning with the one prefix and the rest with the other.
        /// </summary>
        public static IEnumerable<String> Wrap(String Text, String First, String Rest)

            => WrapItems(Text.Split(' ', StringSplitOptions.RemoveEmptyEntries), First, Rest);

        /// <summary>
        /// Items broken into lines of at most <see cref="Width"/> columns,
        /// never inside one - an item too long for a line has one to itself.
        /// </summary>
        public static IEnumerable<String> WrapItems(IEnumerable<String> Items, String First, String Rest)
        {

            var line   = First;
            var empty  = true;

            foreach (var item in Items)
            {

                if (!empty && line.Length + 1 + item.Length > Width)
                {
                    yield return line;
                    line   = Rest;
                    empty  = true;
                }

                line   += empty ? item : " " + item;
                empty   = false;

            }

            yield return line;

        }

        #endregion

        #region Say(Writer, Text)

        /// <summary>
        /// A sentence on the console, kept to 80 columns.
        /// </summary>
        public static void Say(TextWriter Writer, String Text)
        {
            foreach (var line in Wrap(Text, "", ""))
                Writer.WriteLine(line);
        }

        #endregion


        #region (private static) Shorter(Path)

        /// <summary>
        /// A default folder as -h shows it: relative to where the program was
        /// started from, where it is below that.
        /// </summary>
        private static String Shorter(String Path)
        {

            var relative = System.IO.Path.GetRelativePath(Environment.CurrentDirectory, Path);

            return relative.StartsWith("..") || System.IO.Path.IsPathRooted(relative)
                       ? Path
                       : relative;

        }

        #endregion

    }

}
