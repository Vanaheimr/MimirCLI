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

using org.GraphDefined.Vanaheimr.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// How the server is doing: since when it runs, where it answers, how many
    /// logins and mounts it has, and which mounts are missing their directory.
    /// </summary>
    /// <param name="CLI">The command line.</param>
    public class StatusCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                               ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "status";

        #endregion

        #region Suggest(Arguments)

        public override IEnumerable<SuggestionResponse> Suggest(String[] Arguments)

            => Arguments.Length == 1
                   ? MimirCLI.CompleteCommand(CommandName, Arguments[0])
                   : [];

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)
        {

            var server   = cli.Server;
            var missing  = server.Mounts.All.Where(mount => !Directory.Exists(server.FileSystem.ResolveDirectory(mount.Directory))).ToArray();

            return Task.FromResult<String[]>([
                $"Running since {server.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss} ({Describe(DateTimeOffset.UtcNow - server.StartedAt)}), at {server.URL}",
                $"{server.Accounts.Count} login(s), {server.Mounts.All.Count} mount(s)" +
                    (missing.Length > 0
                         ? $" - without their directory: {String.Join(", ", missing.Select(mount => mount.Path))}"
                         : ""),
                $"{server.Server?.Sessions.All.Count ?? 0} browser session(s) - 'sessions' lists them",
                $"{server.Shares.Count} shared link(s) - 'share' lists them",
                $"{server.FileSystem.Locks.Count} WebDAV lock(s) - 'locks' lists them",
                server.SSH is MimirSshServer ssh
                    ? $"{ssh.Sessions.Count} session(s) over SSH, port {ssh.Port} - 'who' lists them"
                    : "SSH off (--no-ssh)",
                .. Certificate(server)
            ]);

        }

        #endregion

        #region (private static) Certificate(Server)

        /// <summary>
        /// The certificate from the ACME certificate authority: until when it
        /// is valid, or that it is still to come, and why not - nothing without
        /// --acme.
        /// </summary>
        private static IEnumerable<String> Certificate(MimirInstance Server)
        {

            if (Server.Acme is not AcmeCertificates acme)
                yield break;

            yield return acme.Certificate is { } certificate
                             ? $"TLS certificate from {acme.Authority}, valid until {certificate.NotAfter.ToLocalTime():yyyy-MM-dd HH:mm}" +
                               (acme.LastError is String failed ? $" - the last renewal failed: {failed}" : "")
                             : $"No TLS certificate from {acme.Authority} yet, the self-signed one is shown" +
                               (acme.LastError is String why ? $" - {why}" : " - it is being fetched");

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} - since when the server runs, where it answers, its logins, mounts, sessions, shared links and locks";

        #endregion


        #region (static) Describe(Duration)

        /// <summary>
        /// A duration as a person says it: "42 seconds", "5 minutes", "3 hours
        /// 12 minutes", "2 days 4 hours".
        /// </summary>
        public static String Describe(TimeSpan Duration)

            => Duration switch {
                   { TotalMinutes: < 1 }  => $"{(Int32) Duration.TotalSeconds} seconds",
                   { TotalHours:   < 1 }  => $"{(Int32) Duration.TotalMinutes} minutes",
                   { TotalDays:    < 1 }  => $"{(Int32) Duration.TotalHours} hours {Duration.Minutes} minutes",
                   _                      => $"{(Int32) Duration.TotalDays} days {Duration.Hours} hours"
               };

        #endregion

    }

}
