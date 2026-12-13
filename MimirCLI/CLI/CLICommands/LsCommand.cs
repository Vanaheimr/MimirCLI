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

using org.GraphDefined.Vanaheimr.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// What a login sees at a path of the virtual file system - to check who
    /// sees what, before telling them to look.
    /// </summary>
    /// <param name="CLI">The command line.</param>
    public class LsCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                           ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "ls";

        #endregion

        #region Suggest(Arguments)

        public override IEnumerable<SuggestionResponse> Suggest(String[] Arguments)
        {

            var logins = cli.Server.Accounts.All.Select(account => account.Login);

            if (Arguments.Length == 1)
                return MimirCLI.Is(CommandName, Arguments[0])
                           ? MimirCLI.CompleteNext   (CommandName, logins)
                           : MimirCLI.CompleteCommand(CommandName, Arguments[0]);

            if (Arguments.Length == 2 && MimirCLI.Is(CommandName, Arguments[0]))
                return MimirCLI.CompleteWord(CommandName, Arguments[1], logins);

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override async Task<String[]> Execute(String[]           Arguments,
                                                     CancellationToken  CancellationToken)
        {

            if (Arguments.Length is < 2 or > 3)
                return [ $"Usage: {Help()}" ];

            if (cli.Server.Accounts.Find(Arguments[1]) is not Account account)
                return [ $"There is no login '{Arguments[1]}'." ];

            try
            {

                var path   = VirtualPath.Parse(Arguments.Length == 3 ? Arguments[2] : "/");
                var view   = cli.Server.FileSystem.For(account);
                var entry  = await view.StatAsync(path, CancellationToken);

                if (!entry.IsDirectory)
                    return [ Line(entry) ];

                var entries = await view.ListAsync(path, CancellationToken);

                return [
                    $"{path} as '{account.Login}' sees it - {entries.Count} entr{(entries.Count == 1 ? "y" : "ies")}{(entry.CanWrite ? ", writable" : ", read-only")}:",
                    .. entries.OrderByDescending(child => child.IsDirectory).
                               ThenBy           (child => child.Name, StringComparer.Ordinal).
                               Select           (child => $"  {Line(child)}")
                ];

            }
            catch (VirtualFileSystemException e)
            {
                return [ $"{e.Error}: {e.Message}" ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} <login> [<path>] - what the login sees at the path of the virtual file system (default: /)";

        #endregion

        #region (private static) Line(Entry)

        private static String Line(FileEntry Entry)

            => (Entry.IsDirectory ? "d" : "-") +
               (Entry.CanWrite    ? "w" : "-") +
               (Entry.CanRemove   ? "x" : "-") + "  " +
               (Entry.IsDirectory ? "" : $"{Entry.Length,12:N0}  ").PadLeft(14) +
               (Entry.Kind is FileEntryKind.File or FileEntryKind.Directory
                    ? Entry.LastModified.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : Entry.Kind.ToString().ToLowerInvariant().PadRight(16)) + "  " +
               Entry.Name + (Entry.IsDirectory ? "/" : "");

        #endregion

    }

}
