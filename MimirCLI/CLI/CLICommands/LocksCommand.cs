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
    /// The WebDAV locks: list them, and end one that is in the way - of a
    /// program that crashed with a file open, which would keep it locked
    /// for up to an hour.
    /// </summary>
    /// <param name="CLI">The command line.</param>
    public class LocksCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                              ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "locks";

        /// <summary>
        /// How much of a token "locks" shows, and "locks remove" needs.
        /// </summary>
        public const Int32 ShortLength = 8;

        private const String prefix = "urn:uuid:";

        private static readonly String[] subcommands = [ "list", "remove" ];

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

            var what = Arguments[1].ToLowerInvariant();

            return (Arguments.Length, what) switch {
                (2, "remove")  => MimirCLI.CompleteNext($"{CommandName} remove", Ids()),
                (2, _)         => MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands),
                (3, "remove")  => MimirCLI.CompleteWord($"{CommandName} remove", Arguments[2], Ids()),
                _              => []
            };

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)
        {

            var locks  = cli.Server.FileSystem.Locks;
            var what   = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            switch (what)
            {

                case "list" when Arguments.Length <= 2:
                {

                    var all = locks.All;
                    var now = DateTimeOffset.UtcNow;

                    if (all.Count == 0)
                        return Task.FromResult<String[]>([ "No WebDAV locks: nothing is held open." ]);

                    return Task.FromResult<String[]>([
                        $"{all.Count} WebDAV lock(s), in memory only:",
                        .. all.Select(held => $"  {Id(held)}  {held.Login,-16} {held.Root}  " +
                                              $"{(held.Exclusive ? "exclusive" : "shared")}{(held.Infinite ? ", with all below" : "")}, " +
                                              $"{StatusCommand.Describe(held.Expires - now)} left")
                    ]);

                }

                case "remove" when Arguments.Length == 3:
                {

                    var id       = Arguments[2].StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? Arguments[2][prefix.Length..] : Arguments[2];
                    var matches  = locks.All.Where(held => held.Token[prefix.Length..].StartsWith(id, StringComparison.OrdinalIgnoreCase)).ToArray();

                    if (id.Length < ShortLength || matches.Length != 1)
                        return Task.FromResult<String[]>([ matches.Length > 1
                                                               ? $"'{Arguments[2]}' fits {matches.Length} locks: give more of it."
                                                               : $"There is no lock {Arguments[2]}. 'locks' lists them." ]);

                    var held = matches[0];

                    locks.Remove(held.Token);

                    cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} ended the WebDAV lock {Id(held)} of '{held.Login}' on {held.Root}.");

                    return Task.FromResult<String[]>([ $"Ended the lock of '{held.Login}' on {held.Root}: others may change it again. " +
                                                        "The program that held it finds out at its next change." ]);

                }

                default:
                    return Task.FromResult<String[]>([ $"Usage: {Help()}" ]);

            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | remove <id>] - the WebDAV locks: what is held open, by whom, for how long; " +
                "'remove' ends one that is in the way";

        #endregion

        #region (private) Id(Lock) / Ids()

        private static String Id(ResourceLock Lock)

            => Lock.Token[prefix.Length..][..ShortLength];

        private IEnumerable<String> Ids()

            => cli.Server.FileSystem.Locks.All.Select(Id);

        #endregion

    }

}
