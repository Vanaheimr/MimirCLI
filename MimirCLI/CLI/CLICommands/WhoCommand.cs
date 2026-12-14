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
    /// Who is signed in over SSH now: the sessions at the command line and
    /// those of SFTP - login, where from, which key, since when - and which of
    /// them is the one asking.
    /// </summary>
    /// <param name="CLI">The command line.</param>
    public class WhoCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                            ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "who";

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

            if (cli.Server.SSH is not MimirSshServer ssh)
                return Task.FromResult<String[]>([ "The command line is not served over SSH (--no-ssh): there is only the console." ]);

            var sessions = ssh.Sessions;

            if (sessions.Count == 0)
                return Task.FromResult<String[]>([ $"Nobody is signed in over SSH ({cli.Server.SSHCommand})." ]);

            return Task.FromResult<String[]>([
                $"{sessions.Count} session(s) over SSH:",
                .. sessions.Select(session => $"  {session.Id,3}  {session.Login,-16} {session.Kind switch { "sftp" => "SFTP ", "sync" => "sync ", _ => "shell" }}  from {session.From}, since {session.Since.ToLocalTime():HH:mm:ss} " +
                                              $"({StatusCommand.Describe(DateTimeOffset.UtcNow - session.Since)})" +
                                              (session.Key is not null ? $", key {session.Key}" : "") +
                                              (cli.Session == session ? "  <- you" : ""))
            ]);

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} - who is signed in over SSH, to the command line or to the files over SFTP; 'sessions end <login>' ends theirs";

        #endregion

    }

}
