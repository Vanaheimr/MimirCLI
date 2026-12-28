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
using org.GraphDefined.Vanaheimr.Hermod.SSH;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// What a login removed and may still have back, and the old versions of
    /// its files: "I deleted the wrong folder" on the telephone.
    /// </summary>
    /// <param name="CLI">The command line.</param>
    public class TrashCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                              ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "trash";

        private static readonly String[] subcommands = [ "restore", "remove", "empty", "versions" ];

        #endregion

        #region Suggest(Arguments)

        public override IEnumerable<SuggestionResponse> Suggest(String[] Arguments)
        {

            var logins = cli.Server.Accounts.All.Select(account => account.Login);

            if (Arguments.Length == 1)
                return MimirCLI.Is(CommandName, Arguments[0])
                           ? MimirCLI.CompleteNext   (CommandName, logins)
                           : MimirCLI.CompleteCommand(CommandName, Arguments[0]);

            if (!MimirCLI.Is(CommandName, Arguments[0]))
                return [];

            if (Arguments.Length == 2)
                return MimirCLI.CompleteWord(CommandName, Arguments[1], logins);

            if (Arguments.Length == 3)
                return MimirCLI.CompleteWord($"{CommandName} {Arguments[1]}", Arguments[2], subcommands);

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override async Task<String[]> Execute(String[]           Arguments,
                                                     CancellationToken  CancellationToken)
        {

            if (Arguments.Length < 2)
                return [ $"Usage: {Help()}" ];

            if (cli.Server.Accounts.Find(Arguments[1]) is not Account account)
                return [ $"There is no login '{Arguments[1]}'." ];

            var view = cli.Server.FileSystem.For(account);
            var what = Arguments.Length > 2 ? Arguments[2].ToLowerInvariant() : "list";

            try
            {

                switch (what)
                {

                    case "list" when Arguments.Length <= 3:
                    {

                        var entries = await view.TrashAsync(VirtualPath.Root, CancellationToken);
                        var keep    = cli.Server.FileSystem.Versions.KeepFor;

                        if (entries.Count == 0)
                            return [ keep > TimeSpan.Zero
                                         ? $"The trash of '{account.Login}' is empty."
                                         : "Nothing removed is kept: this server was started with --keep-versions 0." ];

                        return [
                            $"{entries.Count} removed thing(s) '{account.Login}' may see, kept for {keep.TotalDays:0.#} day(s):",
                            .. entries.Select(entry => $"  {entry.Item.Id}  {Line(entry)}  {entry.Path}{(entry.Item.IsDirectory ? "/" : "")}")
                        ];

                    }

                    case "restore" when Arguments.Length == 4:
                    {
                        var back = await view.RestoreAsync(VirtualPath.Root, Arguments[3], CancellationToken);
                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} brought {back.Path} back from the trash of '{account.Login}'.");
                        return [ $"{back.Path} is back." ];
                    }

                    case "restore" when Arguments.Length == 5:
                    {
                        var back = await view.RestoreVersionAsync(VirtualPath.Parse(Arguments[3]), Arguments[4], CancellationToken);
                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} brought an old version of {back.Path} back, as '{account.Login}'.");
                        return [ $"{back.Path} is what it was then; what it was until now is an old version of it." ];
                    }

                    case "remove" when Arguments.Length == 4:
                    {
                        await view.PurgeAsync(VirtualPath.Root, Arguments[3], CancellationToken);
                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} removed one thing from the trash of '{account.Login}' for good.");
                        return [ "Gone for good." ];
                    }

                    case "empty" when Arguments.Length == 3:
                    {
                        var purged = await view.PurgeAsync(VirtualPath.Root, CancellationToken: CancellationToken);
                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} emptied the trash of '{account.Login}': {purged} thing(s).");
                        return [ $"{purged} thing(s) gone for good." ];
                    }

                    case "versions" when Arguments.Length == 4:
                    {

                        var path      = VirtualPath.Parse(Arguments[3]);
                        var versions  = await view.VersionsAsync(path, CancellationToken);

                        return versions.Count == 0
                                   ? [ $"There is no old version of {path}." ]
                                   : [ $"{versions.Count} old version(s) of {path}:", .. versions.Select(entry => $"  {entry.Item.Id}  {Line(entry)}") ];

                    }

                    default:
                        return [ $"Usage: {Help()}" ];

                }

            }
            catch (VirtualFileSystemException e)
            {
                return [ $"{e.Error}: {e.Message}" ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} <login> [restore <id> | remove <id> | empty | versions <path> | restore <path> <id>] - " +
               "what the login removed and may have back, and the old versions of a file";

        #endregion

        #region (private static) Line(Entry)

        private static String Line(KeptEntry Entry)

            => $"{Entry.Item.At.ToLocalTime():yyyy-MM-dd HH:mm}  {Sizes.Format(Entry.Item.Length),10}" +
               (Entry.Item.By is String by ? $"  by {by}" : "");

        #endregion

    }

}
