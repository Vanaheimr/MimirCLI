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
    /// The browsers signed in and the sessions over SSH: who, from where,
    /// since when - and signing a login out of all of them.
    /// </summary>
    /// <remarks>
    /// Clients that send their login with every request (HTTP Basic) have no
    /// session and are not listed; removing the login or giving it a new
    /// password shuts them out as well.
    /// </remarks>
    /// <param name="CLI">The command line.</param>
    public class SessionsCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                                 ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "sessions";

        private static readonly String[] subcommands = [ "list", "end" ];

        #endregion

        #region Suggest(Arguments)

        public override IEnumerable<SuggestionResponse> Suggest(String[] Arguments)
        {

            if (Arguments.Length == 1)
                return MimirCLI.Is(CommandName, Arguments[0])
                           ? MimirCLI.CompleteNext   (CommandName, subcommands)
                           : MimirCLI.CompleteCommand(CommandName, Arguments[0]);

            if (!MimirCLI.Is(CommandName, Arguments[0]))
                return [];

            IEnumerable<String> signedIn = (cli.Server.Server?.Sessions.All.Select(session => session.Login) ?? []).
                                               Concat(cli.Server.SSH?.Sessions.Select(session => session.Login) ?? []).
                                               Distinct().
                                               Order().
                                               ToArray();

            if (Arguments.Length == 2)
                return Arguments[1].Equals("end", StringComparison.OrdinalIgnoreCase)
                           ? MimirCLI.CompleteNext($"{CommandName} end", signedIn)
                           : MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands);

            if (Arguments.Length == 3 && Arguments[1].Equals("end", StringComparison.OrdinalIgnoreCase))
                return MimirCLI.CompleteWord($"{CommandName} end", Arguments[2], signedIn);

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)
        {

            if (cli.Server.Server?.Sessions is not SessionStore sessions)
                return Task.FromResult<String[]>([ "The server is not running." ]);

            var what = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            switch (what)
            {

                case "list" when Arguments.Length <= 2:
                {

                    var all  = sessions.All;
                    var ssh  = cli.Server.SSH?.Sessions ?? [];

                    return Task.FromResult<String[]>([
                        .. all.Count == 0
                               ? [ "No browser is signed in." ]
                               : (String[]) [
                                     $"{all.Count} browser session(s) - they end after {Describe(sessions.IdleTimeout)} unused, after {Describe(sessions.MaxAge)} at the latest:",
                                     .. all.Select(session => $"  {session.Login,-20} from {session.RemoteAddress,-18} " +
                                                              $"since {session.Created.ToLocalTime():yyyy-MM-dd HH:mm}, " +
                                                              $"last seen {session.LastSeen.ToLocalTime():yyyy-MM-dd HH:mm}, " +
                                                              $"until {sessions.Expires(session).ToLocalTime():yyyy-MM-dd HH:mm}" +
                                                              // A sync client, signed in with an SSH key in place of a password.
                                                              (session.KeyBlob is Byte[] key ? $", with the SSH key {Hermod.SSH.SshFingerprint.Sha256(key)}" : ""))
                                 ],
                        .. cli.Server.SSH is null
                               ? []
                               : ssh.Count == 0
                                     ? [ "Nobody is signed in over SSH." ]
                                     : (String[]) [
                                           $"{ssh.Count} session(s) over SSH:",
                                           .. ssh.Select(session => $"  {session.Login,-20} from {session.From,-18} " +
                                                                    $"since {session.Since.ToLocalTime():yyyy-MM-dd HH:mm}, {session.Kind switch { "sftp" => "the files over SFTP", "sync" => "a sync client", _ => "the command line" }}" +
                                                                    (cli.Session == session ? "  <- you" : ""))
                                       ]
                    ]);

                }

                case "end" when Arguments.Length == 3:
                {

                    var login     = Arguments[2];
                    var ended     = sessions.RemoveAll(login);
                    var endedSSH  = cli.Server.SSH?.End(login, $"{cli.Who} ended it") ?? 0;

                    if (ended > 0 || endedSSH > 0)
                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} signed '{login}' out of {ended} browser(s) and {endedSSH} session(s) over SSH.");

                    return Task.FromResult<String[]>([
                        ended == 0 && endedSSH == 0
                            ? $"'{login}' is signed in nowhere."
                            : $"'{login}' is signed out of {ended} browser(s) and {endedSSH} session(s) over SSH" +
                              (cli.Login == login && endedSSH > 0 ? " - this one among them." : ".")
                    ]);

                }

                default:
                    return Task.FromResult<String[]>([ $"Usage: {Help()}" ]);

            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | end <login>] - the browsers signed in and the sessions over SSH, and signing a login out of all of them";

        #endregion

        #region (private static) Describe(Duration)

        private static String Describe(TimeSpan Duration)

            => Duration.TotalDays >= 1 && Duration.TotalDays == Math.Floor(Duration.TotalDays)
                   ? $"{Duration.TotalDays:0} days"
                   : $"{Duration.TotalHours:0} hours";

        #endregion

    }

}
