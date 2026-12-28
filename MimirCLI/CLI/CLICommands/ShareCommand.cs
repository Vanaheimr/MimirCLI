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

using System.Globalization;

using org.GraphDefined.Vanaheimr.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// The links for people without a login: list them, make one for a
    /// login, take one back.
    /// </summary>
    /// <remarks>
    /// A link made here is a link of the login it is made for, by the same
    /// rule as in the file browser: only what that login may change, and only
    /// as long as it may. The link is shown once - only its hash is kept.
    /// </remarks>
    /// <param name="CLI">The command line.</param>
    public class ShareCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                              ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "share";

        private static readonly String[] subcommands = [ "list", "add", "drop", "remove" ];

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
                (2, "add")     => MimirCLI.CompleteNext($"{CommandName} add",    Logins()),
                (2, "drop")    => MimirCLI.CompleteNext($"{CommandName} drop",   Logins()),
                (2, "remove")  => MimirCLI.CompleteNext($"{CommandName} remove", Ids()),
                (2, _)         => MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands),
                (3, "add")     => MimirCLI.CompleteWord($"{CommandName} add",    Arguments[2], Logins()),
                (3, "drop")    => MimirCLI.CompleteWord($"{CommandName} drop",   Arguments[2], Logins()),
                (3, "remove")  => MimirCLI.CompleteWord($"{CommandName} remove", Arguments[2], Ids()),
                _              => []
            };

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override async Task<String[]> Execute(String[]           Arguments,
                                                     CancellationToken  CancellationToken)
        {

            var shares  = cli.Server.Shares;
            var what    = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            switch (what)
            {

                case "list" when Arguments.Length <= 2:
                {

                    var now = DateTimeOffset.UtcNow;

                    if (shares.All.Count == 0)
                        return [ $"No shared links in {shares.FilePath}. 'share add <login> <path>' makes one; so does the share button in the file browser." ];

                    return [
                        $"{shares.Count} shared link(s) in {shares.FilePath}:",
                        .. shares.All.Select(share => $"  {share.Id}  {share.Login,-16} {share.Path}  " +
                                                      (share.HasExpired(now)
                                                           ? "expired"
                                                           : share.Expires is DateTimeOffset expires
                                                                 ? $"until {expires.ToLocalTime():yyyy-MM-dd HH:mm}"
                                                                 : "until taken back") +
                                                      (share.HasPassword ? ", with a password" : "") +
                                                      (share.Kind == ShareKind.Drop
                                                           ? $", a letter box: {Sizes.Format(share.Received)} arrived{(share.MaxBytes is Int64 most ? $" of {Sizes.Format(most)} at most" : "")}"
                                                           : ""))
                    ];

                }

                case "add"  when Arguments.Length is >= 4 and <= 6:
                case "drop" when Arguments.Length is >= 4 and <= 7:
                {

                    var isDrop = what == "drop";

                    var login = Arguments[2];

                    if (cli.Server.Accounts.Find(login) is not Account account)
                        return [ $"There is no login '{login}'." ];

                    if (!VirtualPath.TryParse(Arguments[3], out var path, out var problem))
                        return [ problem ];

                    // 7 days, as the file browser offers first, unless told otherwise.
                    DateTimeOffset? expires = Arguments.Length == 4 ? DateTimeOffset.UtcNow.AddDays(7) : null;

                    if (Arguments.Length >= 5 && !Arguments[4].Equals("never", StringComparison.OrdinalIgnoreCase))
                    {

                        if (!Int32.TryParse(Arguments[4].TrimEnd('d', 'D'), NumberStyles.None, CultureInfo.InvariantCulture, out var days) || days is < 1 or > 3650)
                            return [ $"'{Arguments[4]}' is no number of days from 1 to 3650, nor 'never'." ];

                        expires = DateTimeOffset.UtcNow.AddDays(days);

                    }

                    Int64? maxBytes = isDrop ? MimirServer.DefaultDropBytes : null;

                    if (isDrop && Arguments.Length >= 6)
                    {

                        if (Arguments[5].Equals("unlimited", StringComparison.OrdinalIgnoreCase))
                            maxBytes = null;

                        else if (Sizes.TryParse(Arguments[5], out var most) && most > 0)
                            maxBytes = most;

                        else
                            return [ $"'{Arguments[5]}' is no size such as 500M or 10G, nor 'unlimited'." ];

                    }

                    var password = Arguments.Length == (isDrop ? 7 : 6) ? Arguments[^1] : null;

                    FileEntry entry;

                    try
                    {
                        entry = await cli.Server.FileSystem.For(account).StatAsync(path, CancellationToken);
                    }
                    catch (VirtualFileSystemException e)
                    {
                        return [ $"'{login}' cannot share {path}: {e.Message}" ];
                    }

                    if (entry.Kind == FileEntryKind.Virtual || !entry.CanWrite)
                        return [ $"'{login}' may not share {path}: {(entry.Kind == FileEntryKind.Virtual ? "it is a directory of Mimir's own" : "it may read it, but not change it")}." ];

                    if (isDrop && !entry.IsDirectory)
                        return [ $"{path} is a file: a letter box is a directory." ];

                    var (share, token) = shares.Create(login, path, expires, password, isDrop ? ShareKind.Drop : ShareKind.Read, MaxBytes: maxBytes);

                    cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} {(isDrop ? "made a letter box of" : "shared")} {path} of '{login}' as {share.Id}" +
                                                         $"{(expires is DateTimeOffset until ? $", until {until:u}" : "")}{(password is not null ? ", with a password" : "")}.");

                    return [
                        $"{cli.Server.URL}s/{token}",
                        (isDrop
                             ? $"  - the letter box {path} of '{login}', shown this once: whoever has the link puts files into it, " +
                               $"{(maxBytes is Int64 limit ? $"{Sizes.Format(limit)} at most" : "as many as there is room for")}, and sees nothing of what is there. It works "
                             : $"  - the link to {path} of '{login}', shown this once. It works ") +
                            (expires is DateTimeOffset end ? $"until {end.ToLocalTime():yyyy-MM-dd HH:mm}" : "until it is taken back") +
                            (password is not null ? ", with the password you gave - which is in this command line's history as well." : ".") +
                            $" 'share remove {share.Id}' takes it back."
                    ];

                }

                case "remove" when Arguments.Length == 3:
                {

                    if (shares.Get(Arguments[2]) is not Share share)
                        return [ $"There is no shared link {Arguments[2]}. 'share' lists them." ];

                    shares.Remove(share.Id);

                    cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} took back the link {share.Id} to {share.Path} of '{share.Login}'.");

                    return [ $"Took back the link {share.Id} to {share.Path} of '{share.Login}': it works no more." ];

                }

                default:
                    return [ $"Usage: {Help()}" ];

            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | add <login> <path> [<days> | never] [<password>] | drop <login> <folder> [<days> | never] [<size> | unlimited] [<password>] | remove <id>] - " +
                "the links for people without a login: a file or folder of a login, to read; " +
                "'add' makes one for 7 days unless told otherwise, and shows it once; " +
                "'drop' makes a letter box: whoever has the link puts files into the folder, and sees nothing of what is there";

        #endregion

        #region (private) Logins() / Ids()

        private IEnumerable<String> Logins()

            => cli.Server.Accounts.All.Select(account => account.Login);

        private IEnumerable<String> Ids()

            => cli.Server.Shares.All.Select(share => share.Id);

        #endregion

    }

}
