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

using System.Text;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Systemd
{

    /// <summary>
    /// The unit --systemd-unit writes: the service, with the switches it was
    /// asked with on its ExecStart= line - see docs/systemd.md.
    /// </summary>
    /// <remarks>
    /// There is no socket unit: Hermod's HTTP server binds its port itself and
    /// cannot take one handed over by systemd yet. Above 1024, as the default
    /// 8443 is, nothing needs one.
    /// </remarks>
    public static class SystemdUnit
    {

        /// <summary>The name the unit goes by.</summary>
        public const String Name            = "mimir";

        /// <summary>Where the service keeps its configuration and its data: StateDirectory=.</summary>
        public const String StateDirectory  = "/var/lib/" + Name;


        #region Service(Settings, Arguments, Program = null)

        /// <summary>
        /// The service unit: the program started with the given switches, as a
        /// user made for it, its folders in <see cref="StateDirectory"/>.
        /// </summary>
        /// <param name="Settings">What the switches made of the settings.</param>
        /// <param name="Arguments">The switches, without --systemd-unit.</param>
        /// <param name="Program">What starts the program; this process by default.</param>
        public static IEnumerable<String> Service(ServerSettings          Settings,
                                                  IReadOnlyList<String>   Arguments,
                                                  IReadOnlyList<String>?  Program = null)
        {

            var arguments = new List<String>(Arguments);

            // A file named relative to where this was typed is somewhere else
            // under systemd, which starts the service in its state directory.
            for (var i = 0; i + 1 < arguments.Count; i++)
                switch (arguments[i])
                {

                    case "--certificate":
                    case "--config":
                    case "--data":
                    case "--frontend":
                        arguments[i + 1] = Absolute(arguments[i + 1]);
                        break;

                    case "--authorize-ssh-key" when arguments[i + 1].IndexOf('=') is var equals and > 0:
                        arguments[i + 1] = arguments[i + 1][..(equals + 1)] + Absolute(arguments[i + 1][(equals + 1)..]);
                        break;

                }

            // The folders: the state directory, unless a switch said otherwise.
            // The defaults - beside a checkout, or the current directory - are
            // nothing a service should depend on.
            if (!arguments.Contains("--config"))
                arguments.AddRange([ "--config", StateDirectory + "/config" ]);

            if (!arguments.Contains("--data"))
                arguments.AddRange([ "--data",   StateDirectory + "/data" ]);

            UInt16[] ports    = Settings.SSHEnabled
                                    ? [ Settings.WebPort, Settings.SSHPort ]
                                    : [ Settings.WebPort ];

            var      lowPorts = ports.Where(port => port is > 0 and < 1024).ToArray();

            yield return $"# {Name}.service - written by MimirCLI --systemd-unit";
            yield return  "#";
            yield return $"#   ... --systemd-unit | sudo tee /etc/systemd/system/{Name}.service";
            yield return  "#   sudo systemctl daemon-reload";
            yield return $"#   sudo systemctl enable --now {Name}.service";
            yield return  "#";
            yield return $"# Its folders are in {StateDirectory}. The first start's password is not in the";
            yield return $"# journal, but in {StateDirectory}/{FirstStartFile.Name}: read it once, then delete it.";

            if (Settings.SSHEnabled)
                yield return $"# The command line is served over SSH: ssh -p {Settings.SSHPort} <login>@127.0.0.1, with a key.";

            if (MimirInstance.IsLoopbackOnly(Settings.WebListenAddress))
                yield return $"# The web port {Settings.WebPort} listens on {Settings.WebListenAddress} only: --web-listen any lets other machines in.";

            yield return  "# A mount the service is to write outside the state directory needs it on";
            yield return  "# a ReadWritePaths= line below, and the service's user - made up by";
            yield return  "# DynamicUser=, or a User= of your own - allowed in.";
            yield return  "";
            yield return  "[Unit]";
            yield return  "Description=File server (Vanaheimr MimirCLI)";
            yield return  "Wants=network-online.target";
            yield return  "After=network-online.target";
            yield return  "";
            yield return  "[Service]";
            yield return  "# Ready once its ports are bound - it says so (READY=1) - not once started.";
            yield return  "Type=notify";
            yield return  "NotifyAccess=main";
            yield return $"ExecStart={String.Join(" ", (Program ?? ThisProgram()).Concat(arguments).Select(Quote))}";
            yield return $"WorkingDirectory={StateDirectory}";
            yield return $"StateDirectory={Name}";
            yield return  "StateDirectoryMode=0700";
            yield return  "DynamicUser=yes";
            yield return  "Restart=on-failure";
            yield return  "RestartSec=5s";
            yield return  "#ReadWritePaths=/srv/files";
            yield return  "";

            if (lowPorts.Length > 0)
            {
                yield return $"# For {String.Join(", ", lowPorts)}: ports below 1024.";
                yield return  "AmbientCapabilities=CAP_NET_BIND_SERVICE";
                yield return  "CapabilityBoundingSet=CAP_NET_BIND_SERVICE";
            }
            else
                yield return  "CapabilityBoundingSet=";

            yield return  "NoNewPrivileges=yes";
            yield return  "ProtectSystem=strict";
            yield return  "ProtectHome=read-only";
            yield return  "PrivateTmp=yes";
            yield return  "PrivateDevices=yes";
            yield return  "ProtectKernelTunables=yes";
            yield return  "ProtectKernelModules=yes";
            yield return  "ProtectControlGroups=yes";
            // AF_NETLINK: .NET reads the network interfaces through it - without
            // it the server dies at its start, "Address family not supported".
            yield return  "RestrictAddressFamilies=AF_INET AF_INET6 AF_UNIX AF_NETLINK";
            yield return  "LockPersonality=yes";
            yield return  "";
            yield return  "[Install]";
            yield return  "WantedBy=multi-user.target";

        }

        #endregion


        #region (private static) Absolute(Path)

        /// <summary>
        /// The path from the current directory, where it is relative; as it is
        /// where it begins at a root - "/etc/..." stays itself on every system.
        /// </summary>
        private static String Absolute(String Path)

            => System.IO.Path.IsPathRooted(Path)
                   ? Path
                   : System.IO.Path.GetFullPath(Path);

        #endregion

        #region (private static) ThisProgram()

        /// <summary>
        /// What started this process: the program itself where it was published
        /// with its own executable, the dotnet host and the assembly otherwise.
        /// </summary>
        private static IReadOnlyList<String> ThisProgram()
        {

            var process   = Environment.ProcessPath ?? "MimirCLI";
            var assembly  = typeof(SystemdUnit).Assembly.Location;

            return Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase) && assembly.Length > 0
                       ? [ process, assembly ]
                       : [ process ];

        }

        #endregion

        #region (internal static) Quote(Word)

        /// <summary>
        /// A word as systemd reads it on ExecStart=: in double quotes where it
        /// has to be, % and $ doubled, which systemd would expand otherwise.
        /// </summary>
        internal static String Quote(String Word)
        {

            var escaped = Word.Replace("%", "%%").Replace("$", "$$");

            if (escaped.Length > 0 && escaped.All(c => Char.IsAsciiLetterOrDigit(c) || "-_./:=@,+[]".Contains(c)))
                return escaped;

            var quoted = new StringBuilder("\"");

            foreach (var c in escaped)
                quoted.Append(c is '"' or '\\' ? $"\\{c}" : c.ToString());

            return quoted.Append('"').ToString();

        }

        #endregion

    }

}
