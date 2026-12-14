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
    /// The logins: list them, add one, give one a new password, put one into
    /// groups, give one SSH keys, remove one.
    /// </summary>
    /// <remarks>
    /// Without a password one is made up and shown once. That is the way to
    /// prefer: a password typed here stays in the history of this command
    /// line, and 'history' shows it to whoever comes to the console next.
    /// A public key is no secret: it can be pasted here as it is.
    /// </remarks>
    /// <param name="CLI">The command line.</param>
    public class UserCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                             ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "user";

        private static readonly String[] subcommands = [ "list", "add", "passwd", "groups", "keys", "remove" ];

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

            var what          = Arguments[1].ToLowerInvariant();
            var needsAccount  = what is "passwd" or "groups" or "keys" or "remove";

            if (Arguments.Length == 2)
                return needsAccount
                           ? MimirCLI.CompleteNext($"{CommandName} {what}", Logins())
                           : MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands);

            if (Arguments.Length == 3 && needsAccount)
                return Logins().Contains(Arguments[2]) && what == "keys"
                           ? MimirCLI.CompleteNext($"{CommandName} {what} {Arguments[2]}", [ "add", "remove" ])
                           : MimirCLI.CompleteWord($"{CommandName} {what}", Arguments[2], Logins());

            if (Arguments.Length == 4 && what == "keys")
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]}", Arguments[3], [ "add", "remove" ]);

            if (Arguments.Length == 5 && what == "keys" && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase))
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]} remove", Arguments[4],
                                             cli.Server.SSHKeys.Of(Arguments[2]).Select(key => key.PublicKey.Sha256Fingerprint));

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)

            => Task.FromResult(Run(Arguments));

        private String[] Run(String[] Arguments)
        {

            var accounts  = cli.Server.Accounts;
            var what      = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            try
            {

                switch (what)
                {

                    case "list" when Arguments.Length <= 2:

                        if (accounts.Count == 0)
                            return [ $"No logins in {accounts.FilePath}: nobody can sign in. 'user add <name>' adds one." ];

                        return [
                            $"{accounts.Count} login(s) in {accounts.FilePath}:",
                            .. accounts.All.Select(account => $"  {account.Login,-20} " +
                                                              (account.Groups.Count > 0 ? String.Join(" ", account.Groups.Select(group => $"@{group}")) : "no groups") +
                                                              (account.Password is null ? "  <- no password, cannot sign in" : ""))
                        ];

                    case "add" when Arguments.Length is 3 or 4:
                    {

                        var login     = Arguments[2];
                        var madeUp    = Arguments.Length == 3;
                        var password  = madeUp ? MimirInstance.MakeUpPassword() : Arguments[3];

                        accounts.Add(login, password);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} added the login '{login}'.");

                        return [
                            madeUp
                                ? $"'{login}' has the password '{password}' - shown this once."
                                : $"'{login}' has the password you gave it. It is in this command line's history as well.",
                            $"Its private directory is {Path.Combine(cli.Server.FileSystem.HomesDirectory ?? "", login)}, made at its first sign-in."
                        ];

                    }

                    case "passwd" when Arguments.Length is 3 or 4:
                    {

                        var login     = Arguments[2];
                        var madeUp    = Arguments.Length == 3;
                        var password  = madeUp ? MimirInstance.MakeUpPassword() : Arguments[3];

                        accounts.SetPassword(login, password);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} gave the login '{login}' a new password.");

                        return [ madeUp
                                     ? $"'{login}' has the password '{password}' now - shown this once."
                                     : $"'{login}' has the password you gave it now. It is in this command line's history as well.",
                                 "Every browser it was signed in with is signed out; sessions over SSH, signed in with a key, go on." ];

                    }

                    case "groups" when Arguments.Length >= 3:
                    {

                        var login = Arguments[2];

                        if (Arguments.Length == 3)
                            return accounts.Find(login) is Account account
                                       ? [ account.Groups.Count > 0
                                               ? $"'{login}' is in {String.Join(" ", account.Groups.Select(group => $"@{group}"))}."
                                               : $"'{login}' is in no group." ]
                                       : [ $"There is no login '{login}'." ];

                        var changed = accounts.SetGroups(login, Arguments[3..]);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} put the login '{login}' into {String.Join(" ", changed.Groups.Select(group => $"@{group}"))}.");

                        return [ $"'{login}' is in {String.Join(" ", changed.Groups.Select(group => $"@{group}"))} now - and in no other group." ];

                    }

                    case "keys" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is not Account account)
                            return [ $"There is no login '{login}'." ];

                        var keys  = cli.Server.SSHKeys.Of(login);

                        if (keys.Count == 0)
                            return [ $"'{login}' has no SSH key. 'user keys {login} add <public key>' gives it one." +
                                     (account.IsIn(Configuration.AdminGroup) ? "" : $" Only the logins of @{Configuration.AdminGroup} get the command line over SSH.") ];

                        return [
                            $"'{login}' has {keys.Count} SSH key(s):",
                            .. keys.Select(key => $"  {key.PublicKey.Sha256Fingerprint}  {key.PublicKey.Algorithm}" +
                                                  (key.PublicKey.Comment.Length > 0 ? $"  {key.PublicKey.Comment}" : "") +
                                                  (key.Options.Count > 0 ? $"  [{String.Join(",", key.Options)}]" : "")),
                            .. account.IsIn(Configuration.AdminGroup)
                                   ? Array.Empty<String>()
                                   : [ $"They let it in to its files over SFTP; it is not in @{Configuration.AdminGroup}, so not to the command line." ]
                        ];

                    }

                    case "keys" when Arguments.Length >= 5 && Arguments[3].Equals("add", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is not Account account)
                            return [ $"There is no login '{login}'." ];

                        if (!cli.Server.SSHKeys.TryAuthorize(login, String.Join(" ", Arguments[4..]), out var added, out var refused))
                            return [ $"Not added: {refused}" ];

                        if (added.Count == 0)
                            return [ $"'{login}' has that key already." ];

                        foreach (var fingerprint in added)
                            cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} gave the login '{login}' the SSH key {fingerprint}.");

                        return [ $"'{login}' may sign in over SSH with {String.Join(", ", added)} now" +
                                 (account.IsIn(Configuration.AdminGroup) ? " - to its files over SFTP, and to the command line." : $" - to its files over SFTP; the command line is for @{Configuration.AdminGroup}.") ];

                    }

                    case "keys" when Arguments.Length == 5 && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        if (!cli.Server.SSHKeys.Remove(login, Arguments[4]))
                            return [ $"'{login}' has no key {Arguments[4]}. 'user keys {login}' lists its keys." ];

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} took the SSH key {Arguments[4]} from the login '{login}'.");

                        return [ $"Took {Arguments[4]} from '{login}'; a session over SSH it signed in with that key is ended." ];

                    }

                    case "remove" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (!accounts.Remove(login))
                            return [ $"There is no login '{login}'." ];

                        var keys    = cli.Server.SSHKeys.RemoveAll(login);
                        var shares  = cli.Server.Shares.RemoveAll(login);
                        var locks   = cli.Server.FileSystem.Locks.RemoveAll(login);
                        var also    = (keys   > 0 ? $", its {keys} SSH key(s)"      : "") +
                                      (shares > 0 ? $", its {shares} shared link(s)" : "") +
                                      (locks  > 0 ? $", its {locks} WebDAV lock(s)"  : "");

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} removed the login '{login}'{also}.");

                        return [ $"Removed '{login}'{also}, and signed it out everywhere. " +
                                 $"Its private directory stays on the disk: {Path.Combine(cli.Server.FileSystem.HomesDirectory ?? "", login)}" ];

                    }

                    default:
                        return [ $"Usage: {Help()}" ];

                }

            }
            catch (ArgumentException e)
            {
                return [ e.Message.Split(" (Parameter")[0] ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | add <login> [<password>] | passwd <login> [<password>] | groups <login> [<group>...] | " +
               $"keys <login> [add <public key> | remove <fingerprint>] | remove <login>] - " +
                "the logins; without a password one is made up and shown once; 'groups' with groups replaces the ones the login is in; " +
               $"'keys' are its SSH keys - the logins of @{Configuration.AdminGroup} get the command line over SSH with them";

        #endregion

        #region (private) Logins()

        private IEnumerable<String> Logins()

            => cli.Server.Accounts.All.Select(account => account.Login);

        #endregion

    }

}
